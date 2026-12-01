import 'package:material_ui/material_ui.dart';

import 'nadzora_onboarding_components.dart';
import 'nadzora_role.dart';
import 'nadzora_sign_up_screen.dart';

class NadzoraSignInScreen extends StatefulWidget {
  const NadzoraSignInScreen({required this.role, super.key});

  final NadzoraRole role;

  @override
  State<NadzoraSignInScreen> createState() => _NadzoraSignInScreenState();
}

class _NadzoraSignInScreenState extends State<NadzoraSignInScreen> {
  final _formKey = GlobalKey<FormState>();
  final _usernameController = TextEditingController();
  final _passwordController = TextEditingController();
  bool _passwordVisible = false;

  @override
  void dispose() {
    _usernameController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  void _submit() {
    if (!_formKey.currentState!.validate()) return;
    showNadzoraNotice(
      context,
      'Sign-in is unavailable because no identity provider is configured.',
    );
  }

  void _showPasswordResetNotice() {
    showNadzoraNotice(
      context,
      'Password reset is unavailable until an identity provider is configured.',
    );
  }

  void _openSignUp() {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => NadzoraSignUpScreen(role: widget.role),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: const Color(0xFFF7FAFF),
    body: NadzoraMedicalBackdrop(
      child: SafeArea(
        child: LayoutBuilder(
          builder: (context, constraints) => SingleChildScrollView(
            child: ConstrainedBox(
              constraints: BoxConstraints(minHeight: constraints.maxHeight),
              child: IntrinsicHeight(
                child: Column(
                  children: [
                    const NadzoraBrandHeader(),
                    Expanded(
                      child: Center(
                        child: Padding(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 32,
                            vertical: 26,
                          ),
                          child: ConstrainedBox(
                            constraints: const BoxConstraints(maxWidth: 430),
                            child: Form(
                              key: _formKey,
                              child: Column(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  const SizedBox(height: 12),
                                  const Text(
                                    'Sign In',
                                    style: TextStyle(
                                      color: nadzoraBlue,
                                      fontSize: 30,
                                      fontWeight: FontWeight.w800,
                                      letterSpacing: -0.6,
                                    ),
                                  ),
                                  const SizedBox(height: 22),
                                  TextFormField(
                                    controller: _usernameController,
                                    textInputAction: TextInputAction.next,
                                    autofillHints: const [
                                      AutofillHints.username,
                                    ],
                                    decoration: _underlineDecoration(
                                      'Username',
                                    ),
                                    validator: (value) =>
                                        value == null || value.trim().isEmpty
                                        ? 'Enter your username.'
                                        : null,
                                  ),
                                  const SizedBox(height: 18),
                                  TextFormField(
                                    controller: _passwordController,
                                    obscureText: !_passwordVisible,
                                    textInputAction: TextInputAction.done,
                                    autofillHints: const [
                                      AutofillHints.password,
                                    ],
                                    onFieldSubmitted: (_) => _submit(),
                                    decoration: _underlineDecoration('Password')
                                        .copyWith(
                                          suffixIcon: IconButton(
                                            tooltip: _passwordVisible
                                                ? 'Hide password'
                                                : 'Show password',
                                            onPressed: () => setState(
                                              () => _passwordVisible =
                                                  !_passwordVisible,
                                            ),
                                            icon: Icon(
                                              _passwordVisible
                                                  ? Icons.visibility
                                                  : Icons.visibility_off,
                                              size: 19,
                                              color: nadzoraMuted,
                                            ),
                                          ),
                                        ),
                                    validator: (value) =>
                                        value == null || value.isEmpty
                                        ? 'Enter your password.'
                                        : null,
                                  ),
                                  const SizedBox(height: 30),
                                  NadzoraPrimaryButton(
                                    label: 'Sign In',
                                    onPressed: _submit,
                                  ),
                                  Align(
                                    alignment: Alignment.centerRight,
                                    child: TextButton(
                                      onPressed: _showPasswordResetNotice,
                                      style: TextButton.styleFrom(
                                        foregroundColor: nadzoraMuted,
                                      ),
                                      child: const Text('Forgot Password?'),
                                    ),
                                  ),
                                  const SizedBox(height: 2),
                                  _OrContinueWithDivider(),
                                  const SizedBox(height: 14),
                                  Row(
                                    children: [
                                      Expanded(
                                        child: _SocialSignInButton(
                                          label: 'Google',
                                          icon: const Text(
                                            'G',
                                            style: TextStyle(
                                              color: Color(0xFF4285F4),
                                              fontSize: 19,
                                              fontWeight: FontWeight.w800,
                                            ),
                                          ),
                                          onPressed: () => showNadzoraNotice(
                                            context,
                                            'Google sign-in is not configured.',
                                          ),
                                        ),
                                      ),
                                      const SizedBox(width: 12),
                                      Expanded(
                                        child: _SocialSignInButton(
                                          label: 'Apple',
                                          icon: const Icon(
                                            Icons.phone_iphone,
                                            size: 18,
                                            color: nadzoraInk,
                                          ),
                                          onPressed: () => showNadzoraNotice(
                                            context,
                                            'Apple sign-in is not configured.',
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                  const SizedBox(height: 14),
                                  Wrap(
                                    alignment: WrapAlignment.center,
                                    crossAxisAlignment:
                                        WrapCrossAlignment.center,
                                    children: [
                                      const Text(
                                        "Don't have an account? ",
                                        style: TextStyle(
                                          color: nadzoraMuted,
                                          fontSize: 12,
                                        ),
                                      ),
                                      TextButton(
                                        onPressed: _openSignUp,
                                        style: TextButton.styleFrom(
                                          foregroundColor: nadzoraBlue,
                                          padding: const EdgeInsets.symmetric(
                                            horizontal: 2,
                                            vertical: 4,
                                          ),
                                          minimumSize: Size.zero,
                                          tapTargetSize:
                                              MaterialTapTargetSize.shrinkWrap,
                                        ),
                                        child: const Text(
                                          'Sign Up',
                                          style: TextStyle(
                                            fontSize: 12,
                                            fontWeight: FontWeight.w700,
                                          ),
                                        ),
                                      ),
                                    ],
                                  ),
                                ],
                              ),
                            ),
                          ),
                        ),
                      ),
                    ),
                    const _AuthFooter(),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    ),
  );
}

InputDecoration _underlineDecoration(String hint) => InputDecoration(
  hintText: hint,
  hintStyle: const TextStyle(color: Color(0xFF334155), fontSize: 16),
  contentPadding: const EdgeInsets.symmetric(vertical: 13),
  enabledBorder: const UnderlineInputBorder(
    borderSide: BorderSide(color: Color(0xFFCBD5E1)),
  ),
  focusedBorder: const UnderlineInputBorder(
    borderSide: BorderSide(color: nadzoraBlue, width: 1.5),
  ),
  errorBorder: const UnderlineInputBorder(
    borderSide: BorderSide(color: Color(0xFFBA1A1A)),
  ),
  focusedErrorBorder: const UnderlineInputBorder(
    borderSide: BorderSide(color: Color(0xFFBA1A1A), width: 1.5),
  ),
);

class _OrContinueWithDivider extends StatelessWidget {
  @override
  Widget build(BuildContext context) => Row(
    children: [
      const Expanded(child: Divider(color: Color(0xFFDAE2EB))),
      Padding(
        padding: const EdgeInsets.symmetric(horizontal: 12),
        child: Text(
          'OR CONTINUE WITH',
          textAlign: TextAlign.center,
          style: TextStyle(
            color: nadzoraMuted.withValues(alpha: 0.75),
            fontSize: 10,
            fontWeight: FontWeight.w600,
            letterSpacing: 0.7,
          ),
        ),
      ),
      const Expanded(child: Divider(color: Color(0xFFDAE2EB))),
    ],
  );
}

class _SocialSignInButton extends StatelessWidget {
  const _SocialSignInButton({
    required this.label,
    required this.icon,
    required this.onPressed,
  });

  final String label;
  final Widget icon;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) => OutlinedButton(
    onPressed: onPressed,
    style: OutlinedButton.styleFrom(
      foregroundColor: nadzoraInk,
      backgroundColor: Colors.white.withValues(alpha: 0.88),
      side: const BorderSide(color: Color(0xFFDEE6EF)),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(13)),
      padding: const EdgeInsets.symmetric(vertical: 12),
    ),
    child: Row(
      mainAxisAlignment: MainAxisAlignment.center,
      children: [
        icon,
        const SizedBox(width: 8),
        Text(label, style: const TextStyle(fontSize: 12)),
      ],
    ),
  );
}

class _AuthFooter extends StatelessWidget {
  const _AuthFooter();

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(20, 10, 20, 18),
    child: Column(
      children: [
        TextButton(
          onPressed: () => Navigator.of(context).maybePop(),
          style: TextButton.styleFrom(foregroundColor: nadzoraMuted),
          child: const Text(
            'Cancel',
            style: TextStyle(fontSize: 13, fontWeight: FontWeight.w500),
          ),
        ),
        const SizedBox(height: 4),
        const NadzoraHomeIndicator(),
      ],
    ),
  );
}
