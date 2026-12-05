import 'package:material_ui/material_ui.dart';
import 'package:nurse_flutter/services/auth_session.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nurse_flutter/main.dart';

void main() {
  testWidgets(
    'shows the nurse shift screen and requires an authenticated session',
    (tester) async {
      await tester.pumpWidget(NurseApp(sessionProvider: _NoSessionProvider()));
      expect(find.text('Nadzora Care'), findsOneWidget);
      await tester.pump(const Duration(seconds: 3));
      await tester.pumpAndSettle();

      expect(find.text('Nurse Partner Ghana'), findsOneWidget);
      expect(find.text('Your shift'), findsOneWidget);
      expect(
        find.textContaining('Sign in through the configured identity provider'),
        findsOneWidget,
      );
      final availabilitySwitch = tester.widget<SwitchListTile>(
        find.byType(SwitchListTile),
      );
      expect(availabilitySwitch.onChanged, isNull);
    },
  );
}

final class _NoSessionProvider implements AuthSessionProvider {
  @override
  Future<AuthSession?> currentSession() async => null;
}
