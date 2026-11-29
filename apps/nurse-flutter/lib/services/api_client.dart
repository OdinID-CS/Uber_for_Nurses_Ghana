import 'dart:convert';
import 'dart:math';

import 'package:http/http.dart' as http;

import 'auth_session.dart';

const apiBaseUrl = String.fromEnvironment(
  'API_BASE_URL',
  defaultValue: 'http://localhost:5262',
);

final class ApiException implements Exception {
  const ApiException(this.message);

  final String message;

  @override
  String toString() => message;
}

final class ApiClient {
  ApiClient({http.Client? client, String? baseUrl})
    : _client = client ?? http.Client(),
      _baseUri = Uri.parse(baseUrl ?? apiBaseUrl);

  final http.Client _client;
  final Uri _baseUri;

  Future<void> setAvailability(AuthSession session, bool online) async {
    await _put('/v1/nurses/me/availability', session, {
      'mode': online ? 'ONLINE_NOW' : 'OFFLINE',
      'serviceZoneIds': ['accra_metro', 'cantonments'],
      'maxTravelKm': 15,
      'acceptedServiceIds': [
        'home_wound_care',
        'post_discharge_support',
        'older_adult_support',
      ],
      'locationConsent': online,
    });
  }

  Future<List<Map<String, dynamic>>> getOffers(AuthSession session) async {
    final response = await _client
        .get(
          _baseUri.resolve('/v1/nurses/me/offers'),
          headers: _sessionHeaders(session),
        )
        .timeout(const Duration(seconds: 15));
    final decoded = _decode(response);
    if (decoded is! List) {
      throw const ApiException(
        'The server returned an unexpected offers response.',
      );
    }

    return decoded.whereType<Map<String, dynamic>>().toList(growable: false);
  }

  Future<Map<String, dynamic>> acceptOffer(
    AuthSession session,
    String offerId,
  ) {
    final idempotencyKey =
        'accept-${DateTime.now().microsecondsSinceEpoch}-${Random.secure().nextInt(1 << 32)}';
    return _post(
      '/v1/offers/${Uri.encodeComponent(offerId)}/accept',
      session,
      const {},
      extraHeaders: {'idempotency-key': idempotencyKey},
    );
  }

  Future<void> declineOffer(AuthSession session, String offerId) async {
    await _post(
      '/v1/offers/${Uri.encodeComponent(offerId)}/decline',
      session,
      const {'reasonCode': 'UNAVAILABLE'},
    );
  }

  Future<Map<String, dynamic>> checkIn(
    AuthSession session,
    String bookingId,
    String pin,
  ) => _post(
    '/v1/bookings/${Uri.encodeComponent(bookingId)}/check-in',
    session,
    {'pin': pin},
  );

  Future<Map<String, dynamic>> checkOut({
    required AuthSession session,
    required String bookingId,
    required String procedureSummary,
    required String observations,
    required String bloodPressure,
    required int? heartRate,
    required bool escalationRequired,
  }) {
    return _post(
      '/v1/bookings/${Uri.encodeComponent(bookingId)}/check-out',
      session,
      {
        'procedureSummary': procedureSummary,
        'patientObservations': observations,
        'escalationRequired': escalationRequired,
        'vitals': {
          'bloodPressure': bloodPressure,
          ...?(heartRate == null ? null : {'heartRateBpm': heartRate}),
        },
      },
    );
  }

  Future<void> _put(
    String path,
    AuthSession session,
    Map<String, Object?> body,
  ) async {
    final response = await _client
        .put(
          _baseUri.resolve(path),
          headers: {
            'Content-Type': 'application/json',
            ..._sessionHeaders(session),
          },
          body: jsonEncode(body),
        )
        .timeout(const Duration(seconds: 15));
    _decode(response);
  }

  Future<Map<String, dynamic>> _post(
    String path,
    AuthSession session,
    Map<String, Object?> body, {
    Map<String, String> extraHeaders = const {},
  }) async {
    final response = await _client
        .post(
          _baseUri.resolve(path),
          headers: {
            'Content-Type': 'application/json',
            ..._sessionHeaders(session),
            ...extraHeaders,
          },
          body: jsonEncode(body),
        )
        .timeout(const Duration(seconds: 15));
    final decoded = _decode(response);
    if (decoded is Map<String, dynamic>) return decoded;
    throw const ApiException('The server returned an unexpected response.');
  }

  Map<String, String> _sessionHeaders(AuthSession session) => {
    'Authorization': 'Bearer ${session.accessToken}',
  };

  Object? _decode(http.Response response) {
    final Object? decoded = response.body.isEmpty
        ? null
        : jsonDecode(response.body);
    if (response.statusCode < 200 || response.statusCode >= 300) {
      final message = decoded is Map<String, dynamic>
          ? (decoded['message'] ?? decoded['error'])?.toString()
          : null;
      throw ApiException(message ?? 'Request failed (${response.statusCode}).');
    }
    return decoded;
  }
}
