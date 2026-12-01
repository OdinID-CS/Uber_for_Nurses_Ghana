import 'package:material_ui/material_ui.dart';

import 'nadzora_onboarding_components.dart';
import 'nadzora_role.dart';
import 'nadzora_sign_in_screen.dart';

class NadzoraRoleSelectionScreen extends StatefulWidget {
  const NadzoraRoleSelectionScreen({
    required this.continueDestination,
    super.key,
  });

  final Widget Function(NadzoraRole role) continueDestination;

  @override
  State<NadzoraRoleSelectionScreen> createState() =>
      _NadzoraRoleSelectionScreenState();
}

class _NadzoraRoleSelectionScreenState
    extends State<NadzoraRoleSelectionScreen> {
  NadzoraRole _selectedRole = NadzoraRole.patient;

  void _continue() {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => widget.continueDestination(_selectedRole),
      ),
    );
  }

  void _openSignIn() {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        builder: (_) => NadzoraSignInScreen(role: _selectedRole),
      ),
    );
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    backgroundColor: const Color(0xFFF7FAFF),
    body: NadzoraMedicalBackdrop(
      child: SafeArea(
        child: Column(
          children: [
            const NadzoraBrandHeader(),
            Expanded(
              child: Center(
                child: SingleChildScrollView(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 20,
                    vertical: 24,
                  ),
                  child: ConstrainedBox(
                    constraints: const BoxConstraints(maxWidth: 430),
                    child: Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        const Text(
                          'Select your journey',
                          textAlign: TextAlign.center,
                          style: TextStyle(
                            color: nadzoraInk,
                            fontSize: 24,
                            fontWeight: FontWeight.w700,
                            letterSpacing: -0.5,
                          ),
                        ),
                        const SizedBox(height: 8),
                        const Text(
                          'Choose how you will be experiencing\n'
                          'Nadzora Care today',
                          textAlign: TextAlign.center,
                          style: TextStyle(
                            color: nadzoraMuted,
                            fontSize: 14,
                            height: 1.5,
                          ),
                        ),
                        const SizedBox(height: 26),
                        _RoleCard(
                          role: NadzoraRole.patient,
                          icon: Icons.volunteer_activism_outlined,
                          description: 'Book consultations, track prescriptions & health',
                          selected: _selectedRole == NadzoraRole.patient,
                          onTap: () => setState(
                            () => _selectedRole = NadzoraRole.patient,
                          ),
                        ),
                        const SizedBox(height: 12),
                        _RoleCard(
                          role: NadzoraRole.healthcareProfessional,
                          icon: Icons.medical_services_outlined,
                          description:
                              'Manage patients, clinics & digital orders',
                          selected:
                              _selectedRole ==
                              NadzoraRole.healthcareProfessional,
                          onTap: () => setState(
                            () => _selectedRole =
                                NadzoraRole.healthcareProfessional,
                          ),
                        ),
                        const SizedBox(height: 24),
                        NadzoraPrimaryButton(
                          label:
                              'Continue as ${_selectedRole == NadzoraRole.patient ? 'Patient' : 'Healthcare Professional'}',
                          icon: Icons.arrow_forward,
                          onPressed: _continue,
                        ),
                        const SizedBox(height: 15),
                        Wrap(
                          alignment: WrapAlignment.center,
                          crossAxisAlignment: WrapCrossAlignment.center,
                          children: [
                            const Text(
                              'Already have an account? ',
                              style: TextStyle(
                                color: nadzoraMuted,
                                fontSize: 12,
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
                                tapTargetSize: MaterialTapTargetSize.shrinkWrap,
                              ),
                              child: const Text(
                                'Sign In',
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
            Padding(
              padding: const EdgeInsets.fromLTRB(20, 8, 20, 18),
              child: Column(
                children: [
                  const Text(
                    'STEP 1 OF 4',
                    style: TextStyle(
                      color: nadzoraMuted,
                      fontSize: 10,
                      fontWeight: FontWeight.w700,
                      letterSpacing: 1.2,
                    ),
                  ),
                  const SizedBox(height: 8),
                  Container(
                    width: 84,
                    height: 4,
                    decoration: BoxDecoration(
                      color: const Color(0xFFBFEAFF),
                      borderRadius: BorderRadius.circular(10),
                    ),
                    alignment: Alignment.centerLeft,
                    child: Container(
                      width: 22,
                      height: 4,
                      decoration: BoxDecoration(
                        color: nadzoraBlue,
                        borderRadius: BorderRadius.circular(10),
                      ),
                    ),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    ),
  );
}

class _RoleCard extends StatelessWidget {
  const _RoleCard({
    required this.role,
    required this.icon,
    required this.description,
    required this.selected,
    required this.onTap,
  });

  final NadzoraRole role;
  final IconData icon;
  final String description;
  final bool selected;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) => Semantics(
    button: true,
    selected: selected,
    label: '${role.title}. $description',
    child: InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(17),
      child: AnimatedContainer(
        duration: const Duration(milliseconds: 180),
        padding: const EdgeInsets.all(12),
        decoration: BoxDecoration(
          color: Colors.white.withValues(alpha: selected ? 0.98 : 0.78),
          borderRadius: BorderRadius.circular(17),
          border: Border.all(
            color: selected ? nadzoraBlue : const Color(0xFFE4EAF1),
            width: selected ? 2 : 1,
          ),
          boxShadow: [
            BoxShadow(
              color: nadzoraInk.withValues(alpha: selected ? 0.07 : 0.03),
              blurRadius: selected ? 16 : 8,
              offset: const Offset(0, 4),
            ),
          ],
        ),
        child: Row(
          children: [
            Container(
              width: 48,
              height: 48,
              decoration: BoxDecoration(
                color: selected
                    ? nadzoraBlue.withValues(alpha: 0.12)
                    : const Color(0xFFF0F2FF),
                borderRadius: BorderRadius.circular(13),
              ),
              child: Icon(
                icon,
                color: selected ? nadzoraBlue : const Color(0xFF68758A),
                size: 25,
              ),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    role.title,
                    style: const TextStyle(
                      color: nadzoraInk,
                      fontSize: 15,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                  const SizedBox(height: 2),
                  Text(
                    description,
                    style: const TextStyle(
                      color: nadzoraMuted,
                      fontSize: 11,
                      height: 1.35,
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(width: 8),
            Container(
              width: 23,
              height: 23,
              decoration: BoxDecoration(
                color: selected ? nadzoraBlue : const Color(0xFFE3E9F1),
                shape: BoxShape.circle,
              ),
              child: selected
                  ? const Icon(Icons.check, color: Colors.white, size: 16)
                  : null,
            ),
          ],
        ),
      ),
    ),
  );
}
