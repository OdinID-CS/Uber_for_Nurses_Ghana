import 'dart:async';
import 'dart:convert';
import 'dart:typed_data';

import 'package:msgpack_dart/msgpack_dart.dart' as msgpack;
import 'package:signalr_netcore/hub_connection.dart';
import 'package:signalr_netcore/hub_connection_builder.dart';
import 'package:signalr_netcore/http_connection_options.dart';
import 'package:signalr_netcore/ihub_protocol.dart';
import 'package:signalr_netcore/msgpack_hub_protocol.dart';

import 'auth_session.dart';

final class NurseLocationFrame {
  const NurseLocationFrame({
    required this.nurseId,
    required this.latitude,
    required this.longitude,
    required this.timestamp,
  });

  final String nurseId;
  final double latitude;
  final double longitude;
  final DateTime timestamp;
}

final class NurseLocationFrameCodec {
  const NurseLocationFrameCodec._();

  static const maximumFrameLength = 256;

  static Uint8List encode({
    required String nurseId,
    required double latitude,
    required double longitude,
    required DateTime timestamp,
  }) {
    final payload = msgpack.serialize([
      nurseId,
      latitude,
      longitude,
      timestamp.toUtc().millisecondsSinceEpoch,
    ]);
    if (payload.length > maximumFrameLength) {
      throw const FormatException('Location frame size is invalid.');
    }
    return payload;
  }

  static NurseLocationFrame decode(Uint8List payload) {
    if (payload.isEmpty || payload.length > maximumFrameLength) {
      throw const FormatException('Location frame size is invalid.');
    }

    final dynamic decoded;
    try {
      decoded = msgpack.deserialize(payload);
    } on msgpack.FormatError {
      throw const FormatException('Location frame is not valid MessagePack.');
    }
    if (decoded is! List ||
        decoded.length != 4 ||
        decoded[0] is! String ||
        (decoded[0] as String).trim().isEmpty ||
        (decoded[0] as String).length > 128 ||
        decoded[1] is! num ||
        decoded[2] is! num ||
        decoded[3] is! num) {
      throw const FormatException('Location frame fields are invalid.');
    }

    final latitude = (decoded[1] as num).toDouble();
    final longitude = (decoded[2] as num).toDouble();
    final timestamp = (decoded[3] as num).toInt();
    if (!latitude.isFinite ||
        !longitude.isFinite ||
        latitude < -90 ||
        latitude > 90 ||
        longitude < -180 ||
        longitude > 180 ||
        (latitude == 0 && longitude == 0) ||
        timestamp <= 0 ||
        timestamp > 8640000000000000) {
      throw const FormatException('Location frame values are invalid.');
    }

    return NurseLocationFrame(
      nurseId: decoded[0] as String,
      latitude: latitude,
      longitude: longitude,
      timestamp: DateTime.fromMillisecondsSinceEpoch(timestamp, isUtc: true),
    );
  }
}

final class TrackingServiceError {
  const TrackingServiceError({required this.code, required this.message});

  final String code;
  final String message;
}

final class TrackingServiceException implements Exception {
  const TrackingServiceException(this.code, this.message);

  final String code;
  final String message;

  @override
  String toString() => message;
}

final class RealTimeTrackingService {
  RealTimeTrackingService({
    required this.sessionProvider,
    required this.hubUri,
  });

  static const _maximumQueuedLocations = 8;

  final AuthSessionProvider sessionProvider;
  final Uri hubUri;
  final StreamController<NurseLocationFrame> _updates =
      StreamController<NurseLocationFrame>.broadcast();
  final StreamController<TrackingServiceError> _errors =
      StreamController<TrackingServiceError>.broadcast();
  final StreamController<Map<String, dynamic>> _bookingOffers =
      StreamController<Map<String, dynamic>>.broadcast();
  final StreamController<String> _availabilityRevocations =
      StreamController<String>.broadcast();

  HubConnection? _connection;
  Future<void>? _connecting;
  Future<void> _sendQueue = Future<void>.value();
  Timer? _heartbeatTimer;
  String? _activeSubject;
  int _queuedLocations = 0;
  bool _disposed = false;
  bool _stopping = false;

  Stream<NurseLocationFrame> get updates => _updates.stream;
  Stream<TrackingServiceError> get errors => _errors.stream;
  Stream<Map<String, dynamic>> get bookingOffers => _bookingOffers.stream;
  Stream<String> get availabilityRevocations => _availabilityRevocations.stream;

  Future<void> connect() async {
    if (_connection?.state == HubConnectionState.Connected) return;
    final existingAttempt = _connecting;
    if (existingAttempt != null) {
      await existingAttempt;
      return;
    }

    final attempt = _connect();
    _connecting = attempt;
    try {
      await attempt;
    } finally {
      if (identical(_connecting, attempt)) _connecting = null;
    }
  }

  Future<void> _connect() async {
    if (_disposed) {
      throw const TrackingServiceException(
        'SERVICE_DISPOSED',
        'Tracking has been shut down.',
      );
    }

    final session = await sessionProvider.currentSession();
    if (session == null || !session.isNurse) {
      throw const TrackingServiceException(
        'NURSE_SESSION_REQUIRED',
        'Sign in with an active nurse account before connecting to live tracking.',
      );
    }
    _activeSubject = session.subject;

    final headers = MessageHeaders()
      ..setHeaderValue(
        MessageHeaders.AuthorizationHeaderName,
        'Bearer ${session.accessToken}',
      );
    final options = HttpConnectionOptions(
      headers: headers,
      accessTokenFactory: _getCurrentAccessToken,
      requestTimeout: 15000,
      logMessageContent: false,
    );
    final connection = HubConnectionBuilder()
        .withUrl(hubUri.toString(), options: options)
        .withHubProtocol(MessagePackHubProtocol())
        .withAutomaticReconnect(
          retryDelays: const [0, 2000, 5000, 10000, 30000],
        )
        .build();

    connection.on('ReceiveLocationUpdate', _handleLocationUpdate);
    connection.on('BookingOffer', _handleBookingOffer);
    connection.on('AvailabilityRevoked', _handleAvailabilityRevoked);
    connection.onreconnecting(({error}) {
      _publishError(
        'TRACKING_RECONNECTING',
        error == null ? 'Live tracking is reconnecting.' : 'Live tracking lost its connection and is attempting to reconnect.',
      );
    });
    connection.onreconnected(({connectionId}) {
      _publishError(
        'TRACKING_RECONNECTED',
        connectionId == null
            ? 'Live tracking connection restored.'
            : 'Live tracking connection restored successfully.',
      );
    });
    connection.onclose(({error}) {
      if (!_stopping && !_disposed) {
        _publishError(
          'TRACKING_DISCONNECTED',
          error == null
              ? 'Live tracking connection closed.'
              : 'Live tracking connection closed after a transport error.',
        );
      }
    });

    _connection = connection;
    try {
      await connection.start();
      _startHeartbeat();
    } catch (_) {
      _connection = null;
      _publishError(
        'TRACKING_CONNECT_FAILED',
        'Could not connect to live tracking. Check your network and sign-in session.',
      );
      throw TrackingServiceException(
        'TRACKING_CONNECT_FAILED',
        'Could not connect to live tracking.',
      );
    }
  }

  Future<String> _getCurrentAccessToken() async {
    final session = await sessionProvider.currentSession();
    if (session == null ||
        !session.isNurse ||
        session.subject != _activeSubject) {
      throw const TrackingServiceException(
        'NURSE_SESSION_REQUIRED',
        'The active nurse sign-in session is no longer available.',
      );
    }
    return session.accessToken;
  }

  Future<void> streamLiveCoordinate(double lat, double lng) {
    if (!lat.isFinite ||
        !lng.isFinite ||
        lat < -90 ||
        lat > 90 ||
        lng < -180 ||
        lng > 180 ||
        (lat == 0 && lng == 0)) {
      return Future<void>.error(
        const TrackingServiceException(
          'INVALID_COORDINATES',
          'The location coordinates are invalid.',
        ),
      );
    }
    if (_queuedLocations >= _maximumQueuedLocations) {
      const error = TrackingServiceException(
        'LOCATION_BACKPRESSURE',
        'Live tracking is sending too slowly; wait before sending another location.',
      );
      _publishError(error.code, error.message);
      return Future<void>.error(error);
    }

    _queuedLocations++;
    final scheduledSend = _sendQueue
        .then<void>((_) async {
          final connection = _connection;
          final subject = _activeSubject;
          if (connection == null ||
              connection.state != HubConnectionState.Connected ||
              subject == null) {
            throw const TrackingServiceException(
              'TRACKING_NOT_CONNECTED',
              'Connect to live tracking before sending a location.',
            );
          }

          final frame = NurseLocationFrameCodec.encode(
            nurseId: subject,
            latitude: lat,
            longitude: lng,
            timestamp: DateTime.now(),
          );

          await connection.invoke('UpdateLocation', args: [frame]);
        })
        .catchError((Object error, StackTrace stackTrace) {
          final trackingError = error is TrackingServiceException
              ? error
              : const TrackingServiceException(
                  'LOCATION_SEND_FAILED',
                  'The live location update could not be sent.',
                );
          _publishError(trackingError.code, trackingError.message);
          throw trackingError;
        });
    _sendQueue = scheduledSend.then<void>(
      (_) {},
      onError: (Object error, StackTrace stackTrace) {},
    );
    return scheduledSend.whenComplete(() => _queuedLocations--);
  }

  void _handleLocationUpdate(List<Object?>? arguments) {
    try {
      if (arguments == null || arguments.length != 1) {
        throw const FormatException('Unexpected location event arguments.');
      }
      final value = arguments.first;
      final Uint8List payload;
      if (value is Uint8List) {
        payload = value;
      } else if (value is List<int>) {
        payload = Uint8List.fromList(value);
      } else {
        throw const FormatException(
          'Location event did not contain a binary frame.',
        );
      }
      _updates.add(NurseLocationFrameCodec.decode(payload));
    } catch (_) {
      _publishError(
        'INVALID_SERVER_LOCATION_FRAME',
        'A location update from the server could not be decoded.',
      );
    }
  }

  void _handleBookingOffer(List<Object?>? arguments) {
    if (arguments == null || arguments.length != 1 || arguments.first is! String) {
      _publishError('INVALID_BOOKING_OFFER', 'The booking offer from the server was invalid.');
      return;
    }
    try {
      final decoded = jsonDecode(arguments.first as String);
      if (decoded is! Map<String, dynamic>) throw const FormatException('Offer JSON was invalid.');
      final offer = decoded;
      if (offer['offerId'] is! String ||
          offer['bookingId'] is! String ||
          offer['nurseId'] is! String ||
          offer['expiresAt'] is! String) {
        throw const FormatException('Required offer fields were missing.');
      }
      if (!_bookingOffers.isClosed) _bookingOffers.add(offer);
    } catch (_) {
      _publishError('INVALID_BOOKING_OFFER', 'The booking offer from the server was invalid.');
    }
  }

  void _handleAvailabilityRevoked(List<Object?>? arguments) {
    if (arguments == null || arguments.length != 1 || arguments.first is! String) return;
    final reason = arguments.first;
    if (reason is String && !_availabilityRevocations.isClosed) {
      _availabilityRevocations.add(reason);
    }
  }

  void _startHeartbeat() {
    _heartbeatTimer?.cancel();
    _heartbeatTimer = Timer.periodic(const Duration(seconds: 45), (_) async {
      final connection = _connection;
      if (connection?.state != HubConnectionState.Connected) return;
      try {
        await connection!.invoke('Heartbeat');
      } catch (_) {
        _publishError(
          'TRACKING_HEARTBEAT_FAILED',
          'The live tracking session could not be refreshed.',
        );
      }
    });
  }

  void _publishError(String code, String message) {
    if (!_disposed && !_errors.isClosed) {
      _errors.add(TrackingServiceError(code: code, message: message));
    }
  }

  Future<void> disconnect() async {
    _heartbeatTimer?.cancel();
    _heartbeatTimer = null;
    final connection = _connection;
    _connection = null;
    if (connection == null) return;

    _stopping = true;
    try {
      await connection.stop();
    } finally {
      _stopping = false;
    }
  }

  Future<void> dispose() async {
    if (_disposed) return;
    await disconnect();
    _disposed = true;
    await _updates.close();
    await _errors.close();
    await _bookingOffers.close();
    await _availabilityRevocations.close();
  }
}
