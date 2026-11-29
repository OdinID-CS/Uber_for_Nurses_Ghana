import 'package:flutter_test/flutter_test.dart';
import 'package:http/http.dart' as http;
import 'package:http/testing.dart';
import 'package:nurse_flutter/services/api_client.dart';
import 'package:nurse_flutter/services/auth_session.dart';

void main() {
  test(
    'authenticates nurse API calls without sending a client-selected identity',
    () async {
      final requests = <http.BaseRequest>[];
      final client = MockClient((request) async {
        requests.add(request);
        return http.Response('{}', 200);
      });
      final session = AuthSession(
        accessToken: 'signed-access-token',
        subject: 'nurse-from-session',
        roles: const {'Nurse'},
        expiresAt: DateTime.utc(2027),
      );

      await ApiClient(client: client).setAvailability(session, true);

      final request = requests.single;
      expect(request.headers['authorization'], 'Bearer signed-access-token');
      expect(request.headers.containsKey('x-nurse-id'), isFalse);
    },
  );
}
