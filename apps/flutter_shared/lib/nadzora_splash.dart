import 'dart:async';
import 'dart:math' as math;

import 'package:material_ui/material_ui.dart';

class NadzoraSplashScreen extends StatefulWidget {
  const NadzoraSplashScreen({
    required this.nextScreen,
    this.minimumDuration = const Duration(milliseconds: 2600),
    super.key,
  });

  final Widget nextScreen;
  final Duration minimumDuration;

  @override
  State<NadzoraSplashScreen> createState() => _NadzoraSplashScreenState();
}

class _NadzoraSplashScreenState extends State<NadzoraSplashScreen>
    with SingleTickerProviderStateMixin {
  late final AnimationController _animationController;
  Timer? _navigationTimer;

  @override
  void initState() {
    super.initState();
    _animationController = AnimationController(
      vsync: this,
      duration: const Duration(milliseconds: 4200),
    )..repeat();
    _navigationTimer = Timer(widget.minimumDuration, _showNextScreen);
  }

  void _showNextScreen() {
    if (!mounted) return;
    Navigator.of(context).pushReplacement(
      PageRouteBuilder<void>(
        pageBuilder: (context, animation, secondaryAnimation) =>
            widget.nextScreen,
        transitionsBuilder: (context, animation, secondaryAnimation, child) {
          final fade = CurvedAnimation(
            parent: animation,
            curve: Curves.easeOutCubic,
          );
          return FadeTransition(opacity: fade, child: child);
        },
        transitionDuration: const Duration(milliseconds: 320),
      ),
    );
  }

  @override
  void dispose() {
    _navigationTimer?.cancel();
    _animationController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    body: DecoratedBox(
      decoration: const BoxDecoration(
        gradient: RadialGradient(
          center: Alignment(0.15, -0.05),
          radius: 1.15,
          colors: [
            Color(0xFF287AF0),
            Color(0xFF1557BF),
            Color(0xFF0D3882),
            Color(0xFF071F4B),
          ],
          stops: [0, 0.38, 0.72, 1],
        ),
      ),
      child: SafeArea(
        child: LayoutBuilder(
          builder: (context, constraints) => Stack(
            fit: StackFit.expand,
            children: [
              AnimatedBuilder(
                animation: _animationController,
                builder: (context, child) => CustomPaint(
                  painter: _AuraPainter(_animationController.value),
                ),
              ),
              _FloatingMedicalIcons(animation: _animationController),
              Column(
                children: [
                  const SizedBox(height: 8),
                  const _StatusAccent(),
                  Expanded(
                    child: LayoutBuilder(
                      builder: (context, contentConstraints) {
                        final cardSide = math
                            .min(
                              math.min(
                                contentConstraints.maxWidth * 0.76,
                                contentConstraints.maxHeight * 0.55,
                              ),
                              300.0,
                            )
                            .clamp(120.0, 300.0);
                        return Center(
                          child: Column(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              _BrandCard(
                                size: cardSide,
                                animation: _animationController,
                              ),
                              const SizedBox(height: 28),
                              SizedBox(
                                width: math.min(
                                  contentConstraints.maxWidth * 0.72,
                                  320.0,
                                ),
                                height: 50,
                                child: CustomPaint(
                                  painter: _HeartbeatPainter(
                                    _animationController.value,
                                  ),
                                ),
                              ),
                            ],
                          ),
                        );
                      },
                    ),
                  ),
                  _SplashFooter(animation: _animationController),
                ],
              ),
            ],
          ),
        ),
      ),
    ),
  );
}

class _StatusAccent extends StatelessWidget {
  const _StatusAccent();

  @override
  Widget build(BuildContext context) => const Align(
    alignment: Alignment.centerLeft,
    child: Padding(
      padding: EdgeInsets.symmetric(horizontal: 32, vertical: 8),
      child: SizedBox(
        width: 20,
        height: 11,
        child: DecoratedBox(
          decoration: BoxDecoration(
            border: Border.fromBorderSide(
              BorderSide(color: Colors.white70, width: 1),
            ),
            borderRadius: BorderRadius.all(Radius.circular(2)),
          ),
          child: Padding(
            padding: EdgeInsets.all(2),
            child: DecoratedBox(
              decoration: BoxDecoration(
                color: Colors.white,
                borderRadius: BorderRadius.all(Radius.circular(1)),
              ),
            ),
          ),
        ),
      ),
    ),
  );
}

class _BrandCard extends StatelessWidget {
  const _BrandCard({required this.size, required this.animation});

  final double size;
  final Animation<double> animation;

  @override
  Widget build(BuildContext context) => AnimatedBuilder(
    animation: animation,
    builder: (context, child) {
      final wave = math.sin(animation.value * math.pi * 2);
      return Transform.translate(
        offset: Offset(0, wave * 5),
        child: Container(
          width: size,
          height: size,
          padding: const EdgeInsets.all(2),
          decoration: BoxDecoration(
            borderRadius: BorderRadius.circular(32),
            gradient: LinearGradient(
              begin: Alignment.topLeft,
              end: Alignment.bottomRight,
              colors: [
                Colors.white.withValues(alpha: 0.78),
                const Color(0xFF7DD3FC).withValues(alpha: 0.52),
                const Color(0xFFC084FC).withValues(alpha: 0.34),
                Colors.white.withValues(alpha: 0.78),
              ],
              stops: [0, 0.34 + animation.value * 0.2, 0.68, 1],
            ),
            boxShadow: [
              BoxShadow(
                color: const Color(0xFF001E50).withValues(alpha: 0.34),
                blurRadius: 38,
                offset: const Offset(0, 20),
              ),
              BoxShadow(
                color: const Color(0xFF38BDF8)
                    .withValues(alpha: 0.16 + wave.abs() * 0.12),
                blurRadius: 38,
              ),
            ],
          ),
          child: ClipRRect(
            borderRadius: BorderRadius.circular(30),
            child: Stack(
              alignment: Alignment.center,
              children: [
                const Positioned.fill(
                  child: DecoratedBox(
                    decoration: BoxDecoration(
                      gradient: LinearGradient(
                        begin: Alignment.topLeft,
                        end: Alignment.bottomRight,
                        colors: [
                          Color(0x665E92C2),
                          Color(0x553F6FAC),
                          Color(0x444588D5),
                        ],
                      ),
                    ),
                  ),
                ),
                Positioned(
                  right: -size * 0.15,
                  bottom: -size * 0.15,
                  child: Container(
                    width: size * 0.65,
                    height: size * 0.65,
                    decoration: BoxDecoration(
                      shape: BoxShape.circle,
                      gradient: RadialGradient(
                        colors: [
                          const Color(0xFF7DD3FC).withValues(alpha: 0.30),
                          const Color(0xFF7DD3FC).withValues(alpha: 0.0),
                        ],
                      ),
                    ),
                  ),
                ),
                Positioned.fill(
                  child: IgnorePointer(
                    child: CustomPaint(
                      painter: _ShimmerPainter(animation.value),
                    ),
                  ),
                ),
                Padding(
                  padding: EdgeInsets.all(size * 0.09),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      SizedBox(
                        width: size * 0.52,
                        height: size * 0.52,
                        child: CustomPaint(painter: _CareLogoPainter()),
                      ),
                      SizedBox(height: size * 0.035),
                      FittedBox(
                        fit: BoxFit.scaleDown,
                        child: Text(
                          'Nadzora Care',
                          maxLines: 1,
                          style: TextStyle(
                            color: Colors.white,
                            fontSize: size * 0.075,
                            fontWeight: FontWeight.w700,
                            letterSpacing: 0.25,
                            shadows: const [
                              Shadow(
                                color: Color(0x88001840),
                                blurRadius: 10,
                                offset: Offset(0, 2),
                              ),
                            ],
                          ),
                        ),
                      ),
                    ],
                  ),
                ),
                Positioned(
                  left: size * 0.12,
                  right: size * 0.12,
                  bottom: 0,
                  child: Container(
                    height: 1.5,
                    decoration: BoxDecoration(
                      gradient: LinearGradient(
                        colors: [
                          Colors.transparent,
                          const Color(0xFFBAE6FD).withValues(alpha: 0.75),
                          Colors.transparent,
                        ],
                      ),
                    ),
                  ),
                ),
              ],
            ),
          ),
        ),
      );
    },
  );
}

class _CareLogoPainter extends CustomPainter {
  @override
  void paint(Canvas canvas, Size size) {
    final scale = math.min(size.width, size.height) / 100;
    canvas.save();
    canvas.translate(
      (size.width - 100 * scale) / 2,
      (size.height - 100 * scale) / 2,
    );
    canvas.scale(scale);

    final glowPaint = Paint()
      ..color = Colors.white.withValues(alpha: 0.32)
      ..maskFilter = const MaskFilter.blur(BlurStyle.normal, 7);
    final whitePaint = Paint()..color = Colors.white;

    final peoplePath = Path()
      ..moveTo(41, 38)
      ..cubicTo(32, 41, 28, 51, 32, 62)
      ..cubicTo(36, 73, 47, 78, 57, 72)
      ..cubicTo(52, 67, 48, 61, 48, 54)
      ..cubicTo(48, 48, 51, 43, 56, 41)
      ..cubicTo(52, 38, 46, 36, 41, 38)
      ..close()
      ..moveTo(57, 37)
      ..cubicTo(66, 34, 76, 40, 80, 50)
      ..cubicTo(84, 59, 82, 68, 76, 73)
      ..lineTo(67, 70)
      ..cubicTo(72, 62, 70, 52, 64, 48)
      ..cubicTo(60, 46, 55, 48, 52, 52)
      ..cubicTo(51, 46, 53, 40, 57, 37)
      ..close();

    final handPath = Path()
      ..moveTo(9, 72)
      ..cubicTo(16, 64, 21, 64, 31, 69)
      ..cubicTo(42, 75, 55, 77, 66, 72)
      ..cubicTo(75, 68, 82, 68, 92, 73)
      ..cubicTo(82, 83, 70, 88, 57, 88)
      ..cubicTo(38, 88, 22, 82, 9, 72)
      ..close();

    canvas.drawCircle(const Offset(43, 28), 7, glowPaint);
    canvas.drawCircle(const Offset(43, 28), 6.5, whitePaint);
    canvas.drawCircle(const Offset(61, 25), 8, glowPaint);
    canvas.drawCircle(const Offset(61, 25), 7.5, whitePaint);
    canvas.drawPath(peoplePath, glowPaint);
    canvas.drawPath(handPath, glowPaint);
    canvas.drawPath(peoplePath, whitePaint);
    canvas.drawPath(handPath, whitePaint);

    final embracePaint = Paint()
      ..color = const Color(0xFFEAF8FF)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 3.2
      ..strokeCap = StrokeCap.round;
    final embracePath = Path()
      ..moveTo(48, 44)
      ..cubicTo(48, 51, 53, 58, 61, 63)
      ..cubicTo(65, 58, 67, 53, 65, 48);
    canvas.drawPath(embracePath, embracePaint);
    canvas.restore();
  }

  @override
  bool shouldRepaint(covariant CustomPainter oldDelegate) => false;
}

class _HeartbeatPainter extends CustomPainter {
  _HeartbeatPainter(this.progress);

  final double progress;

  static final Path _wave = Path()
    ..moveTo(0, 30)
    ..lineTo(75, 30)
    ..lineTo(85, 30)
    ..lineTo(93, 22)
    ..lineTo(101, 30)
    ..lineTo(112, 30)
    ..lineTo(119, 36)
    ..lineTo(127, 7)
    ..lineTo(135, 49)
    ..lineTo(143, 25)
    ..lineTo(150, 30)
    ..lineTo(166, 30)
    ..lineTo(174, 23)
    ..lineTo(182, 30)
    ..lineTo(246, 30)
    ..lineTo(254, 25)
    ..lineTo(261, 30)
    ..lineTo(270, 30)
    ..lineTo(276, 35)
    ..lineTo(282, 12)
    ..lineTo(288, 45)
    ..lineTo(295, 26)
    ..lineTo(301, 30)
    ..lineTo(320, 30);

  @override
  void paint(Canvas canvas, Size size) {
    final sx = size.width / 320;
    final sy = size.height / 60;
    canvas.save();
    canvas.scale(sx, sy);

    final basePaint = Paint()
      ..color = const Color(0x557DD3FC)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 1.5
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round;
    canvas.drawPath(_wave, basePaint);

    final metric = _wave.computeMetrics().first;
    final length = metric.length;
    final end = progress * length;
    final start = end - length * 0.28;
    if (start >= 0) {
      final pulsePath = metric.extractPath(start, end);
      final pulsePaint = Paint()
        ..shader = const LinearGradient(
          colors: [Color(0x007DD3FC), Colors.white, Color(0xFF38BDF8)],
        ).createShader(Rect.fromLTWH(0, 0, 320, 60))
        ..style = PaintingStyle.stroke
        ..strokeWidth = 2.4
        ..strokeCap = StrokeCap.round
        ..strokeJoin = StrokeJoin.round
        ..maskFilter = const MaskFilter.blur(BlurStyle.normal, 1.8);
      canvas.drawPath(pulsePath, pulsePaint);
    }

    canvas.restore();
  }

  @override
  bool shouldRepaint(covariant _HeartbeatPainter oldDelegate) =>
      oldDelegate.progress != progress;
}

class _AuraPainter extends CustomPainter {
  _AuraPainter(this.progress);

  final double progress;

  @override
  void paint(Canvas canvas, Size size) {
    final phase = progress * math.pi * 2;
    final glows = [
      (
        Offset(size.width * (0.18 + 0.06 * math.sin(phase)), size.height * 0.2),
        size.width * 0.30,
        const Color(0xFF38BDF8),
        0.20,
      ),
      (
        Offset(
          size.width * (0.91 + 0.04 * math.cos(phase)),
          size.height * 0.51,
        ),
        size.width * 0.34,
        const Color(0xFF38BDF8),
        0.26,
      ),
      (
        Offset(
          size.width * 0.14,
          size.height * (0.69 + 0.035 * math.sin(phase)),
        ),
        size.width * 0.22,
        const Color(0xFFBAE6FD),
        0.17,
      ),
    ];

    for (final (center, radius, color, opacity) in glows) {
      final paint = Paint()
        ..shader = RadialGradient(
          colors: [
            color.withValues(alpha: opacity),
            color.withValues(alpha: 0),
          ],
        ).createShader(Rect.fromCircle(center: center, radius: radius));
      canvas.drawCircle(center, radius, paint);
    }
  }

  @override
  bool shouldRepaint(covariant _AuraPainter oldDelegate) =>
      oldDelegate.progress != progress;
}

class _ShimmerPainter extends CustomPainter {
  _ShimmerPainter(this.progress);

  final double progress;

  @override
  void paint(Canvas canvas, Size size) {
    final startX = size.width * (progress * 1.8 - 0.8);
    final shimmer = Paint()
      ..shader =
          LinearGradient(
            colors: [
              Colors.transparent,
              Colors.white.withValues(alpha: 0.05),
              Colors.white.withValues(alpha: 0.21),
              Colors.transparent,
            ],
            stops: const [0.35, 0.46, 0.5, 0.61],
          ).createShader(
            Rect.fromLTWH(startX - size.width, 0, size.width * 2, size.height),
          );
    canvas.save();
    canvas.rotate(-0.45);
    canvas.drawRect(
      Rect.fromLTWH(
        startX - size.width,
        -size.height,
        size.width * 2,
        size.height * 3,
      ),
      shimmer,
    );
    canvas.restore();
  }

  @override
  bool shouldRepaint(covariant _ShimmerPainter oldDelegate) =>
      oldDelegate.progress != progress;
}

class _FloatingMedicalIcons extends StatelessWidget {
  const _FloatingMedicalIcons({required this.animation});

  final Animation<double> animation;

  @override
  Widget build(BuildContext context) => IgnorePointer(
    child: AnimatedBuilder(
      animation: animation,
      builder: (context, child) {
        final float = math.sin(animation.value * math.pi * 2) * 10;
        return Stack(
          children: [
            _FloatingIcon(
              icon: Icons.medical_services_outlined,
              size: 75,
              opacity: 0.16,
              left: -12,
              top: MediaQuery.sizeOf(context).height * 0.13 + float,
            ),
            _FloatingIcon(
              icon: Icons.medication_liquid_outlined,
              size: 66,
              opacity: 0.16,
              right: -10,
              top: MediaQuery.sizeOf(context).height * 0.18 - float,
            ),
            _FloatingIcon(
              icon: Icons.medication_outlined,
              size: 54,
              opacity: 0.14,
              left: 18,
              top: MediaQuery.sizeOf(context).height * 0.48 - float,
            ),
            _FloatingIcon(
              icon: Icons.health_and_safety_outlined,
              size: 48,
              opacity: 0.13,
              right: 24,
              top: MediaQuery.sizeOf(context).height * 0.70 + float,
            ),
          ],
        );
      },
    ),
  );
}

class _FloatingIcon extends StatelessWidget {
  const _FloatingIcon({
    required this.icon,
    required this.size,
    required this.opacity,
    required this.top,
    this.left,
    this.right,
  });

  final IconData icon;
  final double size;
  final double opacity;
  final double top;
  final double? left;
  final double? right;

  @override
  Widget build(BuildContext context) => Positioned(
    left: left,
    right: right,
    top: top,
    child: Transform.rotate(
      angle: left == null ? 0.16 : -0.12,
      child: Icon(
        icon,
        size: size,
        color: Colors.white.withValues(alpha: opacity),
        shadows: const [Shadow(color: Color(0x5538BDF8), blurRadius: 18)],
      ),
    ),
  );
}

class _SplashFooter extends StatelessWidget {
  const _SplashFooter({required this.animation});

  final Animation<double> animation;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(24, 8, 24, 16),
    child: Column(
      mainAxisSize: MainAxisSize.min,
      children: [
        const Text(
          'The Aura of Love and Care',
          textAlign: TextAlign.center,
          style: TextStyle(
            color: Colors.white,
            fontSize: 14,
            fontWeight: FontWeight.w700,
            letterSpacing: 0.2,
            shadows: [
              Shadow(
                color: Color(0xAA001D4B),
                blurRadius: 8,
                offset: Offset(0, 2),
              ),
            ],
          ),
        ),
        const SizedBox(height: 14),
        ClipRRect(
          borderRadius: BorderRadius.circular(99),
          child: Container(
            width: 144,
            height: 6,
            decoration: BoxDecoration(
              color: Colors.white.withValues(alpha: 0.20),
              border: Border.all(color: Colors.white.withValues(alpha: 0.38)),
              borderRadius: BorderRadius.circular(99),
            ),
            child: AnimatedBuilder(
              animation: animation,
              builder: (context, child) => Align(
                alignment: Alignment(-1.5 + 3 * animation.value, 0),
                child: Container(
                  width: 82,
                  decoration: BoxDecoration(
                    gradient: const LinearGradient(
                      colors: [
                        Colors.transparent,
                        Colors.white,
                        Color(0xFF38BDF8),
                        Colors.transparent,
                      ],
                    ),
                    boxShadow: [
                      BoxShadow(
                        color: const Color(0xFF38BDF8).withValues(alpha: 0.8),
                        blurRadius: 9,
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ),
        const SizedBox(height: 14),
        Container(
          width: 128,
          height: 4,
          decoration: BoxDecoration(
            color: Colors.white.withValues(alpha: 0.42),
            borderRadius: BorderRadius.circular(8),
            boxShadow: [
              BoxShadow(
                color: Colors.white.withValues(alpha: 0.18),
                blurRadius: 9,
              ),
            ],
          ),
        ),
      ],
    ),
  );
}
