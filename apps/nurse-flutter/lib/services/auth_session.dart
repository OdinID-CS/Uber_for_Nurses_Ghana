import 'dart:convert';

import 'package:flutter_secure_storage/flutter_secure_storage.dart';

final class AuthSession {
  const AuthSession({
    required this.accessToken,
    required this.subject,
    required this.roles,
    required this.expiresAt,
  });

  final String accessToken;
  final String subject;
  final Set<String> roles;
  final DateTime expiresAt;

  bool get isNurse => roles.contains('Nurse');

  static AuthSession fromAccessToken(String token) {
    final parts = token.split('.');
    if (parts.length != 3 || token.trim().isEmpty) {
      throw const AuthSessionException(
        'The stored sign-in session is invalid.',
      );
    }

    try {
      final payload = jsonDecode(
        utf8.decode(base64Url.decode(base64Url.normalize(parts[1]))),
      );
      if (payload is! Map<String, dynamic>) {
        throw const AuthSessionException(
          'The stored sign-in session is invalid.',
        );
      }

      final subject = payload['sub'];
      final expiry = payload['exp'];
      if (subject is! String ||
          subject.trim().isEmpty ||
          subject != subject.trim() ||
          expiry is! num ||
          !expiry.isFinite ||
          expiry <= 0 ||
          expiry > 253402300799) {
        throw const AuthSessionException(
          'The stored sign-in session is incomplete.',
        );
      }

      final expiresAt = DateTime.fromMillisecondsSinceEpoch(
        (expiry * 1000).round(),
        isUtc: true,
      );
      if (!expiresAt.isAfter(DateTime.now().toUtc())) {
        throw const AuthSessionException('Your sign-in session has expired.');
      }

      final roleClaim = payload['role'] ?? payload['roles'];
      final roles = switch (roleClaim) {
        String role => <String>{role},
        List<dynamic> values => values.whereType<String>().toSet(),
        _ => <String>{},
      };

      return AuthSession(
        accessToken: token,
        subject: subject,
        roles: roles,
        expiresAt: expiresAt,
      );
    } on AuthSessionException {
      rethrow;
    } on FormatException {
      throw const AuthSessionException(
        'The stored sign-in session is invalid.',
      );
    }
  }
}

abstract interface class AuthSessionProvider {
  Future<AuthSession?> currentSession();
}

final class AuthSessionStore implements AuthSessionProvider {
  AuthSessionStore({FlutterSecureStorage? storage})
    : _storage = storage ?? const FlutterSecureStorage();

  static const _accessTokenKey = 'access_token';
  final FlutterSecureStorage _storage;

  Future<void> saveAccessToken(String accessToken) async {
    AuthSession.fromAccessToken(accessToken);
    await _storage.write(key: _accessTokenKey, value: accessToken);
  }

  @override
  Future<AuthSession?> currentSession() async {
    final token = await _storage.read(key: _accessTokenKey);
    if (token == null) return null;
    return AuthSession.fromAccessToken(token);
  }

  Future<void> clear() => _storage.delete(key: _accessTokenKey);
}

final class AuthSessionException implements Exception {
  const AuthSessionException(this.message);

  final String message;

  @override
  String toString() => message;
}
