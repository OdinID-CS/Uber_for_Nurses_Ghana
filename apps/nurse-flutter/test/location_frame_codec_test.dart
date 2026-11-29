import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:nurse_flutter/services/real_time_tracking_service.dart';

void main() {
  test('encodes and decodes the SignalR location frame in contract order', () {
    final timestamp = DateTime.utc(2026, 1, 2, 3, 4, 5);

    final payload = NurseLocationFrameCodec.encode(
      nurseId: 'nurse-123',
      latitude: 5.6037,
      longitude: -0.187,
      timestamp: timestamp,
    );
    final decoded = NurseLocationFrameCodec.decode(payload);

    expect(decoded.nurseId, 'nurse-123');
    expect(decoded.latitude, 5.6037);
    expect(decoded.longitude, -0.187);
    expect(decoded.timestamp, timestamp);
  });

  test('rejects malformed or oversized location frames', () {
    expect(
      () => NurseLocationFrameCodec.decode(Uint8List.fromList([193])),
      throwsA(isA<FormatException>()),
    );
    expect(
      () => NurseLocationFrameCodec.decode(
        Uint8List(NurseLocationFrameCodec.maximumFrameLength + 1),
      ),
      throwsA(isA<FormatException>()),
    );
  });
}
