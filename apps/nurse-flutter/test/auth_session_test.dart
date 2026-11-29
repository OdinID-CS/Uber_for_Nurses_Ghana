import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:nurse_flutter/services/auth_session.dart';

void main() {
  test('extracts the active subject and role from an unexpired token', () {
    final token = _token({
      'sub': 'nurse-123',
      'role': 'Nurse',
      'exp':
          DateTime.now()
              .toUtc()
              .add(const Duration(hours: 1))
              .millisecondsSinceEpoch ~/
          1000,
    });

    final session = AuthSession.fromAccessToken(token);

    expect(session.subject, 'nurse-123');
    expect(session.isNurse, isTrue);
  });

  test('rejects expired tokens', () {
    final token = _token({
      'sub': 'nurse-123',
      'role': 'Nurse',
      'exp':
          DateTime.now()
              .toUtc()
              .subtract(const Duration(minutes: 1))
              .millisecondsSinceEpoch ~/
          1000,
    });

    expect(
      () => AuthSession.fromAccessToken(token),
      throwsA(isA<AuthSessionException>()),
    );
  });

  test('rejects tokens without a subject or expiry', () {
    final token = _token({'role': 'Nurse'});

    expect(
      () => AuthSession.fromAccessToken(token),
      throwsA(isA<AuthSessionException>()),
    );
  });
}

String _token(Map<String, Object> payload) {
  final encoded = base64Url
      .encode(utf8.encode(jsonEncode(payload)))
      .replaceAll('=', '');
  return 'header.$encoded.signature';
}
