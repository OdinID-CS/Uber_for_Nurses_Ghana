import 'dart:convert';
import 'dart:math';

import 'package:http/http.dart' as http;

const _defaultApiBaseUrl = String.fromEnvironment(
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
      _baseUri = Uri.parse(baseUrl ?? _defaultApiBaseUrl);

  final http.Client _client;
  final Uri _baseUri;

  Future<Map<String, dynamic>> createQuote({
    required String serviceId,
    required String landmark,
    required int durationMinutes,
    required double latitude,
    required double longitude,
  }) {
    return _post('/v1/care-requests/quote', {
      'serviceId': serviceId,
      'scheduledStart': DateTime.now()
          .add(const Duration(hours: 1))
          .toUtc()
          .toIso8601String(),
      'location': {'latitude': latitude, 'longitude': longitude},
      'landmark': landmark,
      'durationMinutes': durationMinutes,
    });
  }

  Future<Map<String, dynamic>> createCareRequest({
    required String quoteId,
    required String serviceId,
    required String recipientName,
    required String recipientPhone,
    required String address,
    required String landmark,
    required String careSummary,
    required int durationMinutes,
    required double latitude,
    required double longitude,
  }) {
    final idempotencyKey =
        'client-${DateTime.now().microsecondsSinceEpoch}-${Random.secure().nextInt(1 << 32)}';
    return _post(
      '/v1/care-requests',
      {
        'quoteId': quoteId,
        'serviceId': serviceId,
        'scheduledStart': DateTime.now()
            .add(const Duration(hours: 1))
            .toUtc()
            .toIso8601String(),
        'durationMinutes': durationMinutes,
        'location': {'latitude': latitude, 'longitude': longitude},
        'addressPrivate': address,
        'landmark': landmark,
        'careSummaryPrivate': careSummary,
        'recipientDisplayName': recipientName,
        'recipientPhone': recipientPhone,
      },
      headers: {'idempotency-key': idempotencyKey},
    );
  }

  Future<Map<String, dynamic>> getBooking(String bookingId) =>
      _get('/v1/bookings/${Uri.encodeComponent(bookingId)}');

  Future<Map<String, dynamic>> cancelBooking(String bookingId) => _post(
    '/v1/bookings/${Uri.encodeComponent(bookingId)}/cancel',
    {'reason': 'CANCELLED_BY_CLIENT'},
  );

  Future<Map<String, dynamic>> completeJobAndRate({
    required String bookingId,
    required int ratingStars,
    required String reviewText,
    required String ratingToken,
  }) => _post(
    '/v1/bookings/${Uri.encodeComponent(bookingId)}/complete-and-rate',
    {'ratingStars': ratingStars, 'reviewText': reviewText, 'ratingToken': ratingToken},
  );

  Future<Map<String, dynamic>> _get(String path) async {
    final response = await _client
        .get(_baseUri.resolve(path))
        .timeout(const Duration(seconds: 15));
    return _decode(response);
  }

  Future<Map<String, dynamic>> _post(
    String path,
    Map<String, Object?> body, {
    Map<String, String> headers = const {},
  }) async {
    final response = await _client
        .post(
          _baseUri.resolve(path),
          headers: {'Content-Type': 'application/json', ...headers},
          body: jsonEncode(body),
        )
        .timeout(const Duration(seconds: 15));
    return _decode(response);
  }

  Map<String, dynamic> _decode(http.Response response) {
    final Object? decoded = response.body.isEmpty
        ? null
        : jsonDecode(response.body);
    if (response.statusCode < 200 || response.statusCode >= 300) {
      final message = decoded is Map<String, dynamic>
          ? (decoded['message'] ?? decoded['error'])?.toString()
          : null;
      throw ApiException(message ?? 'Request failed (${response.statusCode}).');
    }

    if (decoded is Map<String, dynamic>) {
      return decoded;
    }
    throw const ApiException('The server returned an unexpected response.');
  }
}
