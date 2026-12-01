import 'package:material_ui/material_ui.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:nadzora_splash/nadzora_splash.dart';

void main() {
  testWidgets('shows the Nadzora brand then opens the supplied screen', (
    tester,
  ) async {
    await tester.pumpWidget(
      const MaterialApp(
        home: NadzoraSplashScreen(
          nextScreen: Scaffold(body: Text('Home screen')),
          minimumDuration: Duration(milliseconds: 500),
        ),
      ),
    );

    expect(find.text('Nadzora Care'), findsOneWidget);
    expect(find.text('The Aura of Love and Care'), findsOneWidget);

    await tester.pump(const Duration(milliseconds: 600));
    await tester.pumpAndSettle();

    expect(find.text('Home screen'), findsOneWidget);
    expect(find.text('Nadzora Care'), findsNothing);
  });
}
