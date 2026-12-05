import 'package:material_ui/material_ui.dart';

import 'nadzora_onboarding_components.dart';
import 'nadzora_role.dart';
import 'nadzora_sign_in_screen.dart';

class NadzoraSignUpScreen extends StatefulWidget {
  const NadzoraSignUpScreen({required this.role, super.key});

  final NadzoraRole role;

  @override
  State<NadzoraSignUpScreen> createState() => _NadzoraSignUpScreenState();
}

class _NadzoraSignUpScreenState extends State<NadzoraSignUpScreen> {
  final _formKey = GlobalKey<FormState>();
  final _fullNameController = TextEditingController();
  final _emailController = TextEditingController();
  final _usernameController = TextEditingController();
  final _passwordController = TextEditingController();
  bool _passwordVisible = false;

  @override
  void dispose() {
    _fullNameController.dispose();
    _emailController.dispose();
    _usernameController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  void _submit() {
    if (!_formKey.currentState!.validate()) return;
    showNadzoraNotice(
      context,
      'Account creation is unavailable because no identity provider is configured.',
    );
  }

  void _openSignIn() {
    Navigator.of(context).pushReplacement(
      MaterialPageRoute<void>(
        builder: (_) => NadzoraSignInScreen(role: widget.role),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: const Color(0xFFF1F8FF),
    body: NadzoraMedicalBackdrop(
      child: SafeArea(
        child: LayoutBuilder(
          builder: (context, constraints) => SingleChildScrollView(
            child: ConstrainedBox(
              constraints: BoxConstraints(minHeight: constraints.maxHeight),
              child: IntrinsicHeight(
                child: Column(
                  children: [
                    const NadzoraBrandHeader(
                      brandMarkSize: 28,
                      horizontalPadding: 24,
                    ),
                    Expanded(
                      child: Center(
                        child: Padding(
                          padding: const EdgeInsets.fromLTRB(26, 34, 26, 24),
                          child: ConstrainedBox(
                            constraints: const BoxConstraints(maxWidth: 570),
                            child: Form(
                              key: _formKey,
                              child: Column(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  Text(
                                    'Sign Up',
                                    style: TextStyle(
                                      color: nadzoraBlue,
                                      fontSize:
                                          MediaQuery.sizeOf(context).width > 600
                                          ? 40
                                          : 32,
                                      fontWeight: FontWeight.w800,
                                      letterSpacing: -0.8,
                                    ),
                                  ),
                                  const SizedBox(height: 26),
                                  _SignUpField(
                                    controller: _fullNameController,
                                    hint: 'Full Name',
                                    autofillHints: const [AutofillHints.name],
                                    validator: (value) =>
                                        value == null || value.trim().isEmpty
                                        ? 'Enter your full name.'
                                        : null,
                                  ),
                                  const SizedBox(height: 18),
                                  _SignUpField(
                                    controller: _emailController,
                                    hint: 'Email Id',
                                    keyboardType: TextInputType.emailAddress,
                                    autofillHints: const [AutofillHints.email],
                                    validator: (value) {
                                      final email = value?.trim() ?? '';
                                      if (email.isEmpty ||
                                          !email.contains('@') ||
                                          !email.contains('.')) {
                                        return 'Enter a valid email address.';
                                      }
                                      return null;
                                    },
                                  ),
                                  const SizedBox(height: 18),
                                  _SignUpField(
                                    controller: _usernameController,
                                    hint: 'Username',
                                    autofillHints: const [
                                      AutofillHints.newUsername,
                                    ],
                                    validator: (value) =>
                                        value == null || value.trim().isEmpty
                                        ? 'Choose a username.'
                                        : null,
                                  ),
                                  const SizedBox(height: 18),
                                  _SignUpField(
                                    controller: _passwordController,
                                    hint: 'Password',
                                    obscureText: !_passwordVisible,
                                    autofillHints: const [
                                      AutofillHints.newPassword,
                                    ],
                                    suffix: IconButton(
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
                                    validator: (value) =>
                                        value == null || value.length < 8
                                        ? 'Use at least 8 characters.'
                                        : null,
                                  ),
                                  const SizedBox(height: 28),
                                  NadzoraPrimaryButton(
                                    label: 'Sign Up',
                                    onPressed: _submit,
                                  ),
                                  const SizedBox(height: 14),
                                  Wrap(
                                    alignment: WrapAlignment.center,
                                    crossAxisAlignment:
                                        WrapCrossAlignment.center,
                                    children: [
                                      const Text(
                                        'Already Have An Account? ',
                                        style: TextStyle(
                                          color: nadzoraMuted,
                                          fontSize: 13,
                                        ),
                                      ),
                                      TextButton(
                                        onPressed: _openSignIn,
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
                                          'Sign In',
                                          style: TextStyle(
                                            fontSize: 13,
                                            fontWeight: FontWeight.w600,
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
                    const _SignUpFooter(),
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

class _SignUpField extends StatelessWidget {
  const _SignUpField({
    required this.controller,
    required this.hint,
    this.keyboardType,
    this.autofillHints,
    this.obscureText = false,
    this.suffix,
    this.validator,
  });

  final TextEditingController controller;
  final String hint;
  final TextInputType? keyboardType;
  final Iterable<String>? autofillHints;
  final bool obscureText;
  final Widget? suffix;
  final String? Function(String?)? validator;

  @override
  Widget build(BuildContext context) => TextFormField(
    controller: controller,
    keyboardType: keyboardType,
    autofillHints: autofillHints,
    obscureText: obscureText,
    validator: validator,
    decoration: InputDecoration(
      hintText: hint,
      hintStyle: const TextStyle(color: nadzoraMuted, fontSize: 17),
      filled: true,
      fillColor: Colors.white.withValues(alpha: 0.93),
      contentPadding: const EdgeInsets.symmetric(horizontal: 16, vertical: 16),
      suffixIcon: suffix,
      enabledBorder: const UnderlineInputBorder(
        borderSide: BorderSide(color: Color(0xFF64748B), width: 1.1),
      ),
      focusedBorder: const UnderlineInputBorder(
        borderSide: BorderSide(color: nadzoraBlue, width: 1.6),
      ),
      errorBorder: const UnderlineInputBorder(
        borderSide: BorderSide(color: Color(0xFFBA1A1A)),
      ),
      focusedErrorBorder: const UnderlineInputBorder(
        borderSide: BorderSide(color: Color(0xFFBA1A1A), width: 1.5),
      ),
    ),
  );
}

class _SignUpFooter extends StatelessWidget {
  const _SignUpFooter();

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.fromLTRB(20, 4, 20, 18),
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
