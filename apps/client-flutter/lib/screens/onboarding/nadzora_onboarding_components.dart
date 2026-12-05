import 'package:material_ui/material_ui.dart';

const Color nadzoraBlue = Color(0xFF0EA5E9);
const Color nadzoraInk = Color(0xFF172033);
const Color nadzoraMuted = Color(0xFF64748B);

class NadzoraMedicalBackdrop extends StatelessWidget {
  const NadzoraMedicalBackdrop({required this.child, super.key});

  final Widget child;

  @override
  Widget build(BuildContext context) => Stack(
    fit: StackFit.expand,
    children: [
      const DecoratedBox(
        decoration: BoxDecoration(
          gradient: LinearGradient(
            begin: Alignment.topRight,
            end: Alignment.bottomLeft,
            colors: [Color(0xFFF9FBFF), Color(0xFFE7F5FF)],
          ),
        ),
      ),
      const Positioned(
        top: 72,
        right: 24,
        child: _MedicalAccent(icon: Icons.add, size: 56),
      ),
      const Positioned(
        top: 170,
        left: -12,
        child: _MedicalAccent(icon: Icons.medication_outlined, size: 48),
      ),
      const Positioned(
        top: 360,
        right: -24,
        child: _MedicalAccent(icon: Icons.health_and_safety_outlined, size: 74),
      ),
      const Positioned(
        bottom: 86,
        left: 24,
        child: _MedicalAccent(icon: Icons.add, size: 42),
      ),
      const Positioned(
        bottom: 90,
        right: 28,
        child: _MedicalAccent(icon: Icons.monitor_heart_outlined, size: 64),
      ),
      child,
    ],
  );
}

class _MedicalAccent extends StatelessWidget {
  const _MedicalAccent({required this.icon, required this.size});

  final IconData icon;
  final double size;

  @override
  Widget build(BuildContext context) =>
      Icon(icon, size: size, color: nadzoraBlue.withValues(alpha: 0.13));
}

class NadzoraBrandHeader extends StatelessWidget {
  const NadzoraBrandHeader({
    this.onBack,
    this.brandMarkSize = 25,
    this.horizontalPadding = 20,
    super.key,
  });

  final VoidCallback? onBack;
  final double brandMarkSize;
  final double horizontalPadding;

  @override
  Widget build(BuildContext context) => Padding(
    padding: EdgeInsets.symmetric(horizontal: horizontalPadding, vertical: 8),
    child: Row(
      children: [
        SizedBox(
          width: 40,
          child: IconButton(
            tooltip: 'Go back',
            onPressed: onBack ?? () => Navigator.of(context).maybePop(),
            icon: const Icon(Icons.arrow_back_ios_new, size: 19),
            color: nadzoraInk,
            padding: EdgeInsets.zero,
          ),
        ),
        Expanded(
          child: Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: [
              NadzoraBrandMark(size: brandMarkSize),
              const SizedBox(width: 8),
              const _NadzoraWordmark(),
            ],
          ),
        ),
        const SizedBox(width: 40),
      ],
    ),
  );
}

class NadzoraBrandMark extends StatelessWidget {
  const NadzoraBrandMark({this.size = 28, super.key});

  final double size;

  @override
  Widget build(BuildContext context) => Image.asset(
    'assets/nadzora_mark.png',
    width: size,
    height: size,
    fit: BoxFit.contain,
    color: nadzoraBlue,
    colorBlendMode: BlendMode.srcIn,
    semanticLabel: 'Nadzora Care mark',
  );
}

class _NadzoraWordmark extends StatelessWidget {
  const _NadzoraWordmark();

  @override
  Widget build(BuildContext context) => RichText(
    text: const TextSpan(
      style: TextStyle(
        color: nadzoraInk,
        fontSize: 13,
        fontWeight: FontWeight.w800,
        letterSpacing: 0.55,
      ),
      children: [
        TextSpan(text: 'NADZORA '),
        TextSpan(
          text: 'CARE',
          style: TextStyle(color: nadzoraBlue),
        ),
      ],
    ),
  );
}

class NadzoraPrimaryButton extends StatelessWidget {
  const NadzoraPrimaryButton({
    required this.label,
    required this.onPressed,
    this.icon,
    super.key,
  });

  final String label;
  final VoidCallback onPressed;
  final IconData? icon;

  @override
  Widget build(BuildContext context) => SizedBox(
    width: double.infinity,
    height: 54,
    child: DecoratedBox(
      decoration: BoxDecoration(
        gradient: const LinearGradient(
          begin: Alignment.topCenter,
          end: Alignment.bottomCenter,
          colors: [Color(0xFF38BDF8), nadzoraBlue],
        ),
        borderRadius: BorderRadius.circular(15),
        boxShadow: [
          BoxShadow(
            color: nadzoraBlue.withValues(alpha: 0.23),
            blurRadius: 16,
            offset: const Offset(0, 7),
          ),
        ],
      ),
      child: FilledButton(
        onPressed: onPressed,
        style: FilledButton.styleFrom(
          backgroundColor: Colors.transparent,
          foregroundColor: Colors.white,
          shadowColor: Colors.transparent,
          shape: RoundedRectangleBorder(
            borderRadius: BorderRadius.circular(15),
          ),
        ),
        child: Row(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Flexible(
              child: FittedBox(
                fit: BoxFit.scaleDown,
                child: Text(
                  label,
                  style: const TextStyle(
                    fontSize: 15,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
            ),
            if (icon != null) ...[
              const SizedBox(width: 10),
              Icon(icon, size: 19),
            ],
          ],
        ),
      ),
    ),
  );
}

class NadzoraHomeIndicator extends StatelessWidget {
  const NadzoraHomeIndicator({super.key});

  @override
  Widget build(BuildContext context) => Container(
    width: 128,
    height: 4,
    decoration: BoxDecoration(
      color: const Color(0xFFCBD5E1).withValues(alpha: 0.85),
      borderRadius: BorderRadius.circular(100),
    ),
  );
}

void showNadzoraNotice(BuildContext context, String message) {
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(
      SnackBar(
        content: Text(message),
        behavior: SnackBarBehavior.floating,
        backgroundColor: const Color(0xFF334155),
      ),
    );
}
