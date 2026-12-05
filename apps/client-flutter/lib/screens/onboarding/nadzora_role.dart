enum NadzoraRole { patient, healthcareProfessional }

extension NadzoraRoleLabel on NadzoraRole {
  String get title => switch (this) {
    NadzoraRole.patient => 'Patient & Family Care',
    NadzoraRole.healthcareProfessional => 'Healthcare Professional',
  };
}
