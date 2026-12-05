import 'dart:async';

import 'package:geolocator/geolocator.dart';
import 'package:material_ui/material_ui.dart';
import 'package:nadzora_splash/nadzora_splash.dart';

import 'screens/onboarding/nadzora_role.dart';
import 'screens/onboarding/nadzora_role_selection_screen.dart';
import 'screens/onboarding/nadzora_sign_up_screen.dart';
import 'services/api_client.dart';

void main() {
  runApp(const ClientApp());
}

class ClientApp extends StatelessWidget {
  const ClientApp({super.key});

  @override
  Widget build(BuildContext context) {
    const green = Color(0xFF147A5B);
    return MaterialApp(
      title: 'Nurse Home Care Ghana',
      debugShowCheckedModeBanner: false,
      theme: ThemeData(
        colorScheme: ColorScheme.fromSeed(seedColor: green),
        scaffoldBackgroundColor: const Color(0xFFF6F8F7),
        useMaterial3: true,
        inputDecorationTheme: const InputDecorationTheme(
          border: OutlineInputBorder(),
          filled: true,
          fillColor: Colors.white,
        ),
      ),
      home: NadzoraSplashScreen(
        nextScreen: NadzoraRoleSelectionScreen(
          continueDestination: (role) => switch (role) {
            NadzoraRole.patient => const BookingPage(),
            NadzoraRole.healthcareProfessional => const NadzoraSignUpScreen(
              role: NadzoraRole.healthcareProfessional,
            ),
          },
        ),
      ),
    );
  }
}

class _Service {
  const _Service(
    this.id,
    this.name,
    this.description,
    this.durationMinutes,
    this.estimateMinor,
  );

  final String id;
  final String name;
  final String description;
  final int durationMinutes;
  final int estimateMinor;
}

const _services = [
  _Service(
    'home_wound_care',
    'Home Wound Care',
    'Wound dressing and healing assessment.',
    60,
    18000,
  ),
  _Service(
    'post_discharge_support',
    'Post-Discharge Support',
    'Recovery monitoring and family education.',
    60,
    15000,
  ),
  _Service(
    'older_adult_support',
    'Older Adult Care',
    'Mobility assistance and routine monitoring.',
    90,
    14000,
  ),
];

class BookingPage extends StatefulWidget {
  const BookingPage({super.key});

  @override
  State<BookingPage> createState() => _BookingPageState();
}

class _BookingPageState extends State<BookingPage> {
  final _api = ApiClient();
  final _formKey = GlobalKey<FormState>();
  final _nameController = TextEditingController();
  final _phoneController = TextEditingController();
  final _addressController = TextEditingController();
  final _landmarkController = TextEditingController();
  final _careController = TextEditingController();
  final _latitudeController = TextEditingController();
  final _longitudeController = TextEditingController();
  final _reviewController = TextEditingController();

  _Service _selectedService = _services.first;
  Map<String, dynamic>? _booking;
  Timer? _pollTimer;
  bool _busy = false;
  bool _gettingLocation = false;
  bool _ratingBusy = false;
  int _ratingStars = 5;
  String? _error;

  @override
  void dispose() {
    _pollTimer?.cancel();
    _nameController.dispose();
    _phoneController.dispose();
    _addressController.dispose();
    _landmarkController.dispose();
    _careController.dispose();
    _latitudeController.dispose();
    _longitudeController.dispose();
    _reviewController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    final latitude = double.parse(_latitudeController.text.trim());
    final longitude = double.parse(_longitudeController.text.trim());

    setState(() {
      _busy = true;
      _error = null;
    });

    try {
      final quote = await _api.createQuote(
        serviceId: _selectedService.id,
        landmark: _landmarkController.text.trim(),
        durationMinutes: _selectedService.durationMinutes,
        latitude: latitude,
        longitude: longitude,
      );
      final created = await _api.createCareRequest(
        quoteId: quote['quoteId'] as String,
        serviceId: _selectedService.id,
        recipientName: _nameController.text.trim(),
        recipientPhone: _phoneController.text.trim(),
        address: _addressController.text.trim(),
        landmark: _landmarkController.text.trim(),
        careSummary: _careController.text.trim(),
        durationMinutes: _selectedService.durationMinutes,
        latitude: latitude,
        longitude: longitude,
      );
      if (!mounted) return;
      setState(() => _booking = {
        'bookingId': created['bookingId'],
        'ratingToken': created['ratingToken'],
      });
      _startPolling();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } on FormatException {
      if (mounted) setState(() => _error = 'The server returned invalid data.');
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not create booking: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _useCurrentLocation() async {
    setState(() {
      _gettingLocation = true;
      _error = null;
    });
    try {
      if (!await Geolocator.isLocationServiceEnabled()) {
        throw const ApiException(
          'Enable location services to use your current location.',
        );
      }

      var permission = await Geolocator.checkPermission();
      if (permission == LocationPermission.denied) {
        permission = await Geolocator.requestPermission();
      }
      if (permission == LocationPermission.deniedForever) {
        throw const ApiException(
          'Location permission is permanently denied. Enable it in system settings.',
        );
      }
      if (permission == LocationPermission.denied) {
        throw const ApiException(
          'Location permission is required to use your current location.',
        );
      }

      final position = await Geolocator.getCurrentPosition(
        locationSettings: const LocationSettings(
          accuracy: LocationAccuracy.high,
        ),
      );
      if (!mounted) return;
      setState(() {
        _latitudeController.text = position.latitude.toStringAsFixed(6);
        _longitudeController.text = position.longitude.toStringAsFixed(6);
      });
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) {
        setState(
          () => _error = 'Could not get your current location: $exception',
        );
      }
    } finally {
      if (mounted) setState(() => _gettingLocation = false);
    }
  }

  void _startPolling() {
    _pollTimer?.cancel();
    _pollTimer = Timer.periodic(
      const Duration(seconds: 3),
      (_) => _refreshBooking(),
    );
    _refreshBooking();
  }

  Future<void> _refreshBooking() async {
    final bookingId = _booking?['bookingId'] as String?;
    if (bookingId == null) return;

    try {
      final updated = await _api.getBooking(bookingId);
      if (!mounted) return;
      setState(() => _booking = {
        ...updated,
        if (_booking?['ratingToken'] is String)
          'ratingToken': _booking!['ratingToken'],
      });
      final status = updated['status'] as String? ?? '';
      if (status != 'SEARCHING') _pollTimer?.cancel();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not refresh booking: $exception');
      }
    }
  }

  Future<void> _cancelBooking() async {
    final bookingId = _booking?['id'] as String? ?? _booking?['bookingId'] as String?;
    if (bookingId == null) return;

    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final cancelled = await _api.cancelBooking(bookingId);
      if (mounted) setState(() => _booking = cancelled);
      _pollTimer?.cancel();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not cancel booking: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _submitRating() async {
    final bookingId =
        _booking?['id'] as String? ?? _booking?['bookingId'] as String?;
    final ratingToken = _booking?['ratingToken'] as String?;
    if (bookingId == null || ratingToken == null || _ratingBusy) return;
    setState(() {
      _ratingBusy = true;
      _error = null;
    });
    try {
      final updated = await _api.completeJobAndRate(
        bookingId: bookingId,
        ratingStars: _ratingStars,
        reviewText: _reviewController.text.trim(),
        ratingToken: ratingToken,
      );
      if (mounted) setState(() => _booking = updated);
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } finally {
      if (mounted) setState(() => _ratingBusy = false);
    }
  }

  void _startNewRequest() {
    _pollTimer?.cancel();
    setState(() {
      _booking = null;
      _error = null;
    });
  }

  @override
  Widget build(BuildContext context) {
    final booking = _booking;
    return Scaffold(
      appBar: AppBar(title: const Text('Nurse Home Care Ghana')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(20),
          children: [
            const _EmergencyNotice(),
            const SizedBox(height: 20),
            Text(
              booking == null
                  ? 'Licensed nursing care at your doorstep.'
                  : _bookingTitle(booking),
              style: Theme.of(context).textTheme.headlineSmall
                  ?.copyWith(fontWeight: FontWeight.bold),
            ),
            const SizedBox(height: 8),
            Text(
              booking == null
                  ? 'Book vetted home-care visits in Greater Accra.'
                  : 'Booking ID: ${booking['id'] ?? booking['bookingId'] ?? '—'}',
            ),
            if (_error != null) ...[
              const SizedBox(height: 12),
              _ErrorPanel(message: _error!),
            ],
            if (booking == null) ...[
              const SizedBox(height: 24),
              _buildRequestForm(),
            ] else ...[
              const SizedBox(height: 20),
              _BookingStatusCard(booking: booking),
              if (booking['status'] == 'COMPLETED' && booking['ratingStars'] == null)
                _buildRatingCard(),
              if (booking['ratingStars'] != null)
                Padding(
                  padding: const EdgeInsets.all(12),
                  child: Text('Thanks for rating this visit ${booking['ratingStars']}/5.'),
                ),
              if (booking['status'] == 'SEARCHING')
                OutlinedButton(
                  onPressed: _busy ? null : _cancelBooking,
                  child: const Text('Cancel request'),
                )
              else
                FilledButton(
                  onPressed: _startNewRequest,
                  child: const Text('Book another visit'),
                ),
            ],
            const SizedBox(height: 24),
            const Text(
              'Scheduled, non-emergency nursing care only. For acute distress call Ghana Emergency Services (112 / 193).',
              textAlign: TextAlign.center,
            ),
          ],
        ),
      ),
    );
  }

  Widget _buildRequestForm() {
    final estimate = _selectedService.estimateMinor + 2500;
    return Form(
      key: _formKey,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text('Choose care', style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 8),
          ..._services.map((service) {
            final selected = _selectedService.id == service.id;
            return Card(
              child: ListTile(
                selected: selected,
                onTap: _busy
                    ? null
                    : () => setState(() => _selectedService = service),
                title: Text(service.name),
                subtitle: Text(
                  '${service.durationMinutes} minutes · ${service.description}',
                ),
                trailing: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(
                      'GH₵ ${(service.estimateMinor / 100).toStringAsFixed(0)}',
                    ),
                    const SizedBox(width: 8),
                    Icon(selected ? Icons.check_circle : Icons.circle_outlined),
                  ],
                ),
              ),
            );
          }),
          const SizedBox(height: 16),
          Text(
            'Patient and location',
            style: Theme.of(context).textTheme.titleMedium,
          ),
          const SizedBox(height: 8),
          _field(_nameController, 'Patient display name'),
          _field(
            _phoneController,
            'Phone number',
            keyboardType: TextInputType.phone,
            validator: (value) => value == null || value.trim().length < 7
                ? 'Enter a valid phone number.'
                : null,
          ),
          _field(_addressController, 'Private street address'),
          _field(_landmarkController, 'Neighborhood or landmark'),
          const Padding(
            padding: EdgeInsets.only(bottom: 8),
            child: Text(
              'Share your current location or enter coordinates manually.',
            ),
          ),
          Align(
            alignment: Alignment.centerLeft,
            child: OutlinedButton.icon(
              onPressed: _busy || _gettingLocation ? null : _useCurrentLocation,
              icon: _gettingLocation
                  ? const SizedBox.square(
                      dimension: 18,
                      child: CircularProgressIndicator(strokeWidth: 2),
                    )
                  : const Icon(Icons.my_location),
              label: Text(
                _gettingLocation
                    ? 'Getting location...'
                    : 'Use current location',
              ),
            ),
          ),
          _field(
            _latitudeController,
            'Latitude',
            keyboardType: const TextInputType.numberWithOptions(
              decimal: true,
              signed: true,
            ),
            validator: (value) {
              final coordinate = double.tryParse(value?.trim() ?? '');
              return coordinate == null ||
                      !coordinate.isFinite ||
                      coordinate < -90 ||
                      coordinate > 90
                  ? 'Enter a latitude between -90 and 90.'
                  : null;
            },
          ),
          _field(
            _longitudeController,
            'Longitude',
            keyboardType: const TextInputType.numberWithOptions(
              decimal: true,
              signed: true,
            ),
            validator: (value) {
              final coordinate = double.tryParse(value?.trim() ?? '');
              final latitude = double.tryParse(_latitudeController.text.trim());
              return coordinate == null ||
                      !coordinate.isFinite ||
                      coordinate < -180 ||
                      coordinate > 180 ||
                      (coordinate == 0 && latitude == 0)
                  ? 'Enter a longitude between -180 and 180.'
                  : null;
            },
          ),
          _field(_careController, 'Care summary for the nurse', maxLines: 3),
          const SizedBox(height: 12),
          Card(
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                children: [
                  _priceRow(
                    _selectedService.name,
                    _selectedService.estimateMinor,
                  ),
                  _priceRow('Travel fee (estimate)', 2500),
                  const Divider(),
                  _priceRow('Estimated total', estimate, bold: true),
                  const SizedBox(height: 8),
                  const Text(
                    'Final price is returned by the server before booking.',
                  ),
                ],
              ),
            ),
          ),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: _busy ? null : _submit,
            child: _busy
                ? const SizedBox.square(
                    dimension: 20,
                    child: CircularProgressIndicator(strokeWidth: 2),
                  )
                : Text(
                    'Get quote and request · GH₵ ${(estimate / 100).toStringAsFixed(2)}',
                  ),
          ),
        ],
      ),
    );
  }

  Widget _buildRatingCard() => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const Text('Rate your nurse', style: TextStyle(fontWeight: FontWeight.w600)),
          Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: List.generate(5, (index) => IconButton(
              onPressed: _ratingBusy ? null : () => setState(() => _ratingStars = index + 1),
              icon: Icon(index < _ratingStars ? Icons.star : Icons.star_border, color: Colors.amber),
              tooltip: '${index + 1} stars',
            )),
          ),
          TextField(
            controller: _reviewController,
            maxLength: 2000,
            maxLines: 3,
            decoration: const InputDecoration(labelText: 'Review (optional)'),
          ),
          FilledButton(
            onPressed: _ratingBusy ? null : _submitRating,
            child: Text(_ratingBusy ? 'Submitting…' : 'Submit rating'),
          ),
        ],
      ),
    ),
  );

  Widget _field(
    TextEditingController controller,
    String label, {
    TextInputType? keyboardType,
    int maxLines = 1,
    String? Function(String?)? validator,
  }) {
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: TextFormField(
        controller: controller,
        keyboardType: keyboardType,
        maxLines: maxLines,
        decoration: InputDecoration(labelText: label),
        validator:
            validator ??
            (value) => value == null || value.trim().isEmpty
                ? 'This field is required.'
                : null,
      ),
    );
  }

  Widget _priceRow(String title, int amountMinor, {bool bold = false}) {
    final style = TextStyle(
      fontWeight: bold ? FontWeight.bold : FontWeight.normal,
    );
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 4),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Text(title, style: style),
          Text('GH₵ ${(amountMinor / 100).toStringAsFixed(2)}', style: style),
        ],
      ),
    );
  }

  String _bookingTitle(Map<String, dynamic> booking) {
    return switch (booking['status']) {
      'ASSIGNED' || 'EN_ROUTE' || 'ARRIVED' => 'Your nurse is assigned',
      'IN_PROGRESS' => 'Your visit is in progress',
      'COMPLETED' => 'Visit completed',
      'CANCELLED' => 'Booking cancelled',
      _ => 'Finding an available nurse…',
    };
  }
}

class _EmergencyNotice extends StatelessWidget {
  const _EmergencyNotice();

  @override
  Widget build(BuildContext context) {
    return const Card(
      color: Color(0xFFFDF2F2),
      child: Padding(
        padding: EdgeInsets.all(14),
        child: Text(
          'NON-EMERGENCY SERVICE\nFor chest pain, severe bleeding, or acute distress, call 112 / 193 immediately.',
          style: TextStyle(color: Color(0xFF7F1D1D)),
        ),
      ),
    );
  }
}

class _BookingStatusCard extends StatelessWidget {
  const _BookingStatusCard({required this.booking});

  final Map<String, dynamic> booking;

  @override
  Widget build(BuildContext context) {
    final status = booking['status'] as String? ?? 'UNKNOWN';
    final nurse = booking['assignedNurse'] is Map<String, dynamic>
        ? booking['assignedNurse'] as Map<String, dynamic>
        : null;
    final pin = booking['visitPin'] as String?;
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              status.replaceAll('_', ' '),
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (nurse != null) ...[
              const SizedBox(height: 12),
              Text(nurse['displayName']?.toString() ?? 'Assigned nurse'),
              Text(nurse['cadre']?.toString() ?? ''),
            ],
            if (pin != null && pin.isNotEmpty) ...[
              const SizedBox(height: 16),
              Text(
                'Visit PIN: $pin',
                style: Theme.of(context).textTheme.headlineMedium,
              ),
              const Text('Share this PIN with your nurse when they arrive.'),
            ],
            if (status == 'SEARCHING')
              const Padding(
                padding: EdgeInsets.only(top: 12),
                child: Text(
                  'Status refreshes automatically while the app is open.',
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _ErrorPanel extends StatelessWidget {
  const _ErrorPanel({required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    return Card(
      color: const Color(0xFFFFEBEE),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Text(message, style: const TextStyle(color: Color(0xFFB91C1C))),
      ),
    );
  }
}
