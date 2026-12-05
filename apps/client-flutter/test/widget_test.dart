import 'package:client_flutter/main.dart';
import 'package:client_flutter/screens/onboarding/nadzora_onboarding_components.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

void main() {
  testWidgets('splash opens role selection and patient booking', (
    tester,
  ) async {
    await tester.pumpWidget(const ClientApp());

    expect(find.text('Nadzora Care'), findsOneWidget);
    expect(find.text('The Aura of Love and Care'), findsOneWidget);
    await tester.pump(const Duration(seconds: 3));
    await tester.pumpAndSettle();

    expect(find.text('Select your journey'), findsOneWidget);
    await tester.tap(find.text('Continue as Patient'));
    await tester.pumpAndSettle();

    expect(find.text('Nurse Home Care Ghana'), findsOneWidget);
    expect(
      find.text('Licensed nursing care at your doorstep.'),
      findsOneWidget,
    );
    expect(find.text('Patient and location'), findsOneWidget);
    expect(find.text('Use current location'), findsOneWidget);
  });

  testWidgets(
    'auth screens do not claim success without an identity provider',
    (tester) async {
      tester.view.physicalSize = const Size(390, 844);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.resetPhysicalSize);
      addTearDown(tester.view.resetDevicePixelRatio);

      await tester.pumpWidget(const ClientApp());
      await tester.pump(const Duration(seconds: 3));
      await tester.pumpAndSettle();

      final signInLink = find.widgetWithText(TextButton, 'Sign In');
      await tester.ensureVisible(signInLink);
      await tester.tap(signInLink);
      await tester.pumpAndSettle();

      final signInFields = find.byType(TextFormField);
      await tester.enterText(signInFields.at(0), 'amanurse');
      await tester.enterText(signInFields.at(1), 'secure-pass-123');
      final signInSubmit = find.widgetWithText(NadzoraPrimaryButton, 'Sign In');
      await tester.ensureVisible(signInSubmit);
      await tester.tap(signInSubmit);
      await tester.pumpAndSettle();
      expect(
        find.text(
          'Sign-in is unavailable because no identity provider is configured.',
        ),
        findsOneWidget,
      );

      final signUpLink = find.widgetWithText(TextButton, 'Sign Up');
      await tester.ensureVisible(signUpLink);
      await tester.tap(signUpLink);
      await tester.pumpAndSettle();

      final fields = find.byType(TextFormField);
      await tester.enterText(fields.at(0), 'Ama Nurse');
      await tester.enterText(fields.at(1), 'ama@example.com');
      await tester.enterText(fields.at(2), 'amanurse');
      await tester.enterText(fields.at(3), 'secure-pass-123');
      final submitButton = find.widgetWithText(NadzoraPrimaryButton, 'Sign Up');
      await tester.ensureVisible(submitButton);
      await tester.tap(submitButton);
      await tester.pumpAndSettle();

      expect(
        find.text(
          'Account creation is unavailable because no identity provider is configured.',
        ),
        findsOneWidget,
      );
    },
  );
}
