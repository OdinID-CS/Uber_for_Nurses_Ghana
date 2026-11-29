import 'package:client_flutter/main.dart';
import 'package:flutter_test/flutter_test.dart';

void main() {
  testWidgets('shows the home-care booking form', (tester) async {
    await tester.pumpWidget(const ClientApp());

    expect(find.text('Nurse Home Care Ghana'), findsOneWidget);
    expect(
      find.text('Licensed nursing care at your doorstep.'),
      findsOneWidget,
    );
    expect(find.text('Patient and location'), findsOneWidget);
    expect(find.text('Use current location'), findsOneWidget);
  });
}
