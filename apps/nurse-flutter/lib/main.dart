import 'dart:async';

import 'package:geolocator/geolocator.dart';
import 'package:material_ui/material_ui.dart';
import 'package:nadzora_splash/nadzora_splash.dart';

import 'services/auth_session.dart';
import 'services/api_client.dart';
import 'services/real_time_tracking_service.dart';

void main() {
  runApp(const NurseApp());
}

class NurseApp extends StatelessWidget {
  const NurseApp({super.key, this.sessionProvider});

  final AuthSessionProvider? sessionProvider;

  @override
  Widget build(BuildContext context) {
    const green = Color(0xFF147A5B);
    return MaterialApp(
      title: 'Nurse Partner Ghana',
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
        nextScreen: NurseShiftPage(sessionProvider: sessionProvider),
      ),
    );
  }
}

class NurseShiftPage extends StatefulWidget {
  const NurseShiftPage({super.key, this.sessionProvider});

  final AuthSessionProvider? sessionProvider;

  @override
  State<NurseShiftPage> createState() => _NurseShiftPageState();
}

class _NurseShiftPageState extends State<NurseShiftPage> {
  final _api = ApiClient();
  final _pinController = TextEditingController();
  final _procedureController = TextEditingController();
  final _observationsController = TextEditingController();
  final _bloodPressureController = TextEditingController();
  final _heartRateController = TextEditingController();
  final _signupFormKey = GlobalKey<FormState>();
  final _displayNameController = TextEditingController();
  final _cadreController = TextEditingController();
  final _credentialController = TextEditingController();
  final _phoneController = TextEditingController();
  final _skillsController = TextEditingController();
  final _clientReviewController = TextEditingController();

  Timer? _offerPollTimer;
  Timer? _countdownTimer;
  StreamSubscription<Position>? _locationSubscription;
  StreamSubscription<TrackingServiceError>? _trackingErrorSubscription;
  StreamSubscription<NurseLocationFrame>? _locationUpdateSubscription;
  StreamSubscription<Map<String, dynamic>>? _bookingOfferSubscription;
  StreamSubscription<String>? _availabilityRevocationSubscription;
  late final AuthSessionProvider _sessionProvider;
  late final RealTimeTrackingService _tracking;
  AuthSession? _session;
  Map<String, dynamic>? _offer;
  Map<String, dynamic>? _activeVisit;
  Map<String, dynamic>? _completedVisit;
  bool _online = false;
  bool _busy = false;
  bool _polling = false;
  bool _sessionLoading = true;
  bool _escalationRequired = false;
  bool _profileRequired = false;
  int _clientRatingStars = 5;
  String? _error;
  NurseLocationFrame? _lastLocationUpdate;

  @override
  void initState() {
    super.initState();
    _sessionProvider = widget.sessionProvider ?? AuthSessionStore();
    _tracking = RealTimeTrackingService(
      sessionProvider: _sessionProvider,
      hubUri: Uri.parse(apiBaseUrl).resolve('/hubs/tracking'),
    );
    _trackingErrorSubscription = _tracking.errors.listen((event) {
      if (mounted) {
        setState(() {
          _error = event.code == 'TRACKING_RECONNECTED'
              ? null
              : '${event.code}: ${event.message}';
        });
      }
    });
    _locationUpdateSubscription = _tracking.updates.listen((event) {
      if (mounted) setState(() => _lastLocationUpdate = event);
    });
    _bookingOfferSubscription = _tracking.bookingOffers.listen((offer) {
      if (!mounted || !_online) return;
      setState(() => _offer = offer);
      _startCountdown();
    });
    _availabilityRevocationSubscription = _tracking.availabilityRevocations.listen((reason) {
      if (reason == 'OFFER_TIMEOUT') unawaited(_handleAvailabilityRevoked());
    });
    unawaited(_loadSession());
  }

  @override
  void dispose() {
    _offerPollTimer?.cancel();
    _countdownTimer?.cancel();
    _pinController.dispose();
    _procedureController.dispose();
    _observationsController.dispose();
    _bloodPressureController.dispose();
    _heartRateController.dispose();
    _displayNameController.dispose();
    _cadreController.dispose();
    _credentialController.dispose();
    _phoneController.dispose();
    _skillsController.dispose();
    _clientReviewController.dispose();
    unawaited(_locationSubscription?.cancel());
    unawaited(_trackingErrorSubscription?.cancel());
    unawaited(_locationUpdateSubscription?.cancel());
    unawaited(_bookingOfferSubscription?.cancel());
    unawaited(_availabilityRevocationSubscription?.cancel());
    unawaited(_tracking.dispose());
    super.dispose();
  }

  Future<void> _loadSession() async {
    try {
      final session = await _sessionProvider.currentSession();
      if (session?.isNurse == true) {
        try {
          await _api.getMyProfile(session!);
        } on ApiException catch (exception) {
          if (exception.code != 'NURSE_NOT_FOUND') rethrow;
          if (mounted) {
            setState(() {
              _session = session;
              _sessionLoading = false;
              _profileRequired = true;
              _error = null;
            });
          }
          return;
        }
      }
      if (!mounted) return;
      setState(() {
        _session = session;
        _sessionLoading = false;
        if (session != null && !session.isNurse) {
          _error = 'The active account does not have the Nurse role.';
        }
      });
    } on AuthSessionException catch (exception) {
      if (mounted) {
        setState(() {
          _sessionLoading = false;
          _error = exception.message;
        });
      }
    } catch (exception) {
      if (mounted) {
        setState(() {
          _sessionLoading = false;
          _error = 'Could not read the secure sign-in session: $exception';
        });
      }
    }
  }

  Future<void> _submitSignup() async {
    if (!_signupFormKey.currentState!.validate()) return;
    final session = _session;
    if (session == null || !session.isNurse) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final skills = _skillsController.text
          .split(',')
          .map((skill) => skill.trim())
          .where((skill) => skill.isNotEmpty)
          .toSet()
          .toList(growable: false);
      await _api.signUp(
        session: session,
        displayName: _displayNameController.text.trim(),
        cadre: _cadreController.text.trim(),
        credentialNumber: _credentialController.text.trim(),
        phone: _phoneController.text.trim(),
        skills: skills,
      );
      if (!mounted) return;
      setState(() {
        _profileRequired = false;
        _error = 'Profile submitted. Verification is required before you can go online.';
      });
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _rateCompletedClient() async {
    final session = _session;
    final booking = _completedVisit;
    final bookingId = booking?['id'] as String? ?? booking?['bookingId'] as String?;
    if (session == null || bookingId == null || _busy) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final rated = await _api.rateClient(
        session: session,
        bookingId: bookingId,
        ratingStars: _clientRatingStars,
        reviewText: _clientReviewController.text.trim(),
      );
      if (mounted) setState(() => _completedVisit = rated);
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> toggleAvailabilityState(bool online) async {
    final session = _session;
    if (session == null || !session.isNurse) {
      setState(() => _error = 'An active nurse sign-in session is required.');
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    var trackingConnected = false;
    var availabilitySaved = false;
    try {
      await _api.setAvailability(session, online);
      availabilitySaved = true;
      if (online) {
        await _ensureLocationPermission();
        await _tracking.connect();
        trackingConnected = true;
        await _startLocationStreaming();
      }
      if (!mounted) return;
      setState(() => _online = online);
      if (online) {
        _startOfferPolling();
      } else {
        await _stopLocationStreaming();
        await _tracking.disconnect();
        _offerPollTimer?.cancel();
        _countdownTimer?.cancel();
        setState(() => _offer = null);
      }
    } on ApiException catch (exception) {
      if (trackingConnected) {
        await _stopLocationStreaming();
        await _tracking.disconnect();
      }
      if (availabilitySaved && online) {
        try {
          await _api.setAvailability(session, false);
        } catch (_) {}
      }
      if (mounted) {
        setState(() => _error = exception.message);
      }
    } on TrackingServiceException catch (exception) {
      if (trackingConnected) {
        await _stopLocationStreaming();
        await _tracking.disconnect();
      }
      if (availabilitySaved && online) {
        try {
          await _api.setAvailability(session, false);
        } catch (_) {}
      }
      if (mounted) {
        setState(() => _error = '${exception.code}: ${exception.message}');
      }
    } catch (exception) {
      if (trackingConnected) {
        await _stopLocationStreaming();
        await _tracking.disconnect();
      }
      if (availabilitySaved && online) {
        try {
          await _api.setAvailability(session, false);
        } catch (_) {}
      }
      if (mounted) {
        setState(() => _error = 'Could not change availability: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _ensureLocationPermission() async {
    if (!await Geolocator.isLocationServiceEnabled()) {
      throw const ApiException('Enable location services before going online.');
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
        'Location permission is required while you are online.',
      );
    }
  }

  Future<void> _startLocationStreaming() async {
    await _locationSubscription?.cancel();
    final initialPosition = await Geolocator.getCurrentPosition(
      locationSettings: const LocationSettings(accuracy: LocationAccuracy.high),
    );
    await _tracking.streamLiveCoordinate(
      initialPosition.latitude,
      initialPosition.longitude,
    );
    _locationSubscription =
        Geolocator.getPositionStream(
          locationSettings: const LocationSettings(
            accuracy: LocationAccuracy.high,
            distanceFilter: 25,
          ),
        ).listen(
          (position) {
            unawaited(
              _tracking
                  .streamLiveCoordinate(position.latitude, position.longitude)
                  .catchError((Object error) {
                    if (mounted) {
                      setState(
                        () => _error = 'Live location update failed: $error',
                      );
                    }
                  }),
            );
          },
          onError: (Object error) {
            if (mounted) {
              setState(() => _error = 'Live location stream failed: $error');
            }
          },
        );
  }

  Future<void> _stopLocationStreaming() async {
    await _locationSubscription?.cancel();
    _locationSubscription = null;
  }

  Future<void> _handleAvailabilityRevoked() async {
    _offerPollTimer?.cancel();
    _countdownTimer?.cancel();
    await _stopLocationStreaming();
    await _tracking.disconnect();
    if (!mounted) return;
    setState(() {
      _online = false;
      _offer = null;
      _error = 'You were set offline after an offer timed out.';
    });
  }

  void _startOfferPolling() {
    _offerPollTimer?.cancel();
    _fetchOffers();
    _offerPollTimer = Timer.periodic(
      const Duration(seconds: 4),
      (_) => _fetchOffers(),
    );
  }

  Future<void> _fetchOffers() async {
    final session = _session;
    if (!_online || _activeVisit != null || _polling || session == null) return;
    _polling = true;
    try {
      final offers = await _api.getOffers(session);
      final now = DateTime.now();
      final open =
          offers.where((offer) {
            final expiry = DateTime.tryParse(
              offer['expiresAt']?.toString() ?? '',
            );
            return offer['status'] == 'OPEN' &&
                expiry != null &&
                expiry.isAfter(now);
          }).toList()..sort((left, right) {
            final leftExpiry = DateTime.parse(left['expiresAt'] as String);
            final rightExpiry = DateTime.parse(right['expiresAt'] as String);
            return leftExpiry.compareTo(rightExpiry);
          });
      if (!mounted) return;
      setState(() {
        _offer = open.isEmpty ? null : open.first;
        _error = null;
      });
      if (_offer != null) _startCountdown();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) setState(() => _error = 'Could not load offers: $exception');
    } finally {
      _polling = false;
    }
  }

  void _startCountdown() {
    _countdownTimer?.cancel();
    _countdownTimer = Timer.periodic(const Duration(seconds: 1), (_) {
      final expiry = DateTime.tryParse(_offer?['expiresAt']?.toString() ?? '');
      if (expiry == null || !expiry.isAfter(DateTime.now())) {
        _countdownTimer?.cancel();
        setState(() => _offer = null);
        _fetchOffers();
      } else if (mounted) {
        setState(() {});
      }
    });
  }

  Future<void> _acceptOffer() async {
    final offer = _offer;
    final session = _session;
    if (offer == null || session == null) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final accepted = await _api.acceptOffer(
        session,
        offer['offerId'] as String,
      );
      if (!mounted) return;
      setState(() {
        _activeVisit = {
          'bookingId': accepted['bookingId'],
          'status': accepted['status'],
          'visit': accepted['visit'],
        };
        _offer = null;
        _pinController.clear();
      });
      _countdownTimer?.cancel();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
      _fetchOffers();
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not accept offer: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _declineOffer() async {
    final offer = _offer;
    final session = _session;
    if (offer == null || session == null) return;
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      await _api.declineOffer(session, offer['offerId'] as String);
      if (mounted) setState(() => _offer = null);
      _countdownTimer?.cancel();
      _fetchOffers();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not decline offer: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _checkIn() async {
    final visit = _activeVisit;
    final session = _session;
    if (visit == null || session == null) return;
    final pin = _pinController.text.trim();
    if (pin.length != 4) {
      setState(
        () => _error = 'Enter the four-digit Visit PIN provided by the family.',
      );
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final updated = await _api.checkIn(
        session,
        visit['bookingId'] as String,
        pin,
      );
      if (mounted) {
        setState(() => _activeVisit = {...visit, 'status': updated['status']});
      }
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not verify Visit PIN: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _completeVisit() async {
    final visit = _activeVisit;
    final session = _session;
    if (visit == null || session == null) return;
    if (_procedureController.text.trim().isEmpty ||
        _observationsController.text.trim().isEmpty) {
      setState(
        () =>
            _error = 'Complete the procedure summary and patient observations.',
      );
      return;
    }
    setState(() {
      _busy = true;
      _error = null;
    });
    try {
      final completed = await _api.checkOut(
        session: session,
        bookingId: visit['bookingId'] as String,
        procedureSummary: _procedureController.text.trim(),
        observations: _observationsController.text.trim(),
        bloodPressure: _bloodPressureController.text.trim(),
        heartRate: int.tryParse(_heartRateController.text.trim()),
        escalationRequired: _escalationRequired,
      );
      if (!mounted) return;
      setState(() {
        _completedVisit = completed;
        _activeVisit = null;
        _pinController.clear();
      });
      _startOfferPolling();
    } on ApiException catch (exception) {
      if (mounted) setState(() => _error = exception.message);
    } catch (exception) {
      if (mounted) {
        setState(() => _error = 'Could not complete visit: $exception');
      }
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final canChangeAvailability =
        !_busy && !_sessionLoading && _session?.isNurse == true;
    final visit = _activeVisit;
    final visitDetails = visit?['visit'] is Map<String, dynamic>
        ? visit!['visit'] as Map<String, dynamic>
        : null;
    return Scaffold(
      appBar: AppBar(title: const Text('Nurse Partner Ghana')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(20),
          children: [
            Text(
              'Your shift',
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            const SizedBox(height: 12),
            if (_profileRequired)
              _signupCard()
            else
            Card(
              child: SwitchListTile(
                activeColor: const Color(0xFF147A5B),
                title: Text(_online ? "You're online" : "You're offline"),
                subtitle: Text(
                  _online
                      ? 'Checking for nearby visit offers'
                      : 'Go online when ready for visits',
                ),
                value: _online,
                onChanged: canChangeAvailability ? toggleAvailabilityState : null,
              ),
            ),
            if (_sessionLoading)
              const _MessageCard(message: 'Checking secure sign-in session...')
            else if (_session == null && _error == null)
              const _MessageCard(
                message: 'Sign in through the configured identity provider to use nurse actions.',
              ),
            if (_lastLocationUpdate != null)
              _MessageCard(
                message:
                    'Live tracking active · ${_lastLocationUpdate!.latitude.toStringAsFixed(5)}, '
                    '${_lastLocationUpdate!.longitude.toStringAsFixed(5)}',
              ),
            if (_error != null) _MessageCard(message: _error!, isError: true),
            if (_offer != null && visit == null) ...[
              const SizedBox(height: 12),
              _offerCard(),
            ],
            if (visit != null && visitDetails != null) ...[
              const SizedBox(height: 12),
              _visitCard(visit, visitDetails),
            ],
            if (_completedVisit != null && visit == null) ...[
              const SizedBox(height: 12),
              _MessageCard(
                message:
                    'Visit completed: ${_completedVisit!['id'] ?? 'booking updated'}',
              ),
              if (_completedVisit!['nurseRatingStars'] == null)
                _rateClientCard()
              else
                _MessageCard(message: 'You rated this client ${_completedVisit!['nurseRatingStars']}/5.'),
            ],
            const SizedBox(height: 24),
            const Text(
              'Nurse actions are sent to the server. No local success fallback is used.',
              textAlign: TextAlign.center,
            ),
          ],
        ),
      ),
    );
  }

  Widget _rateClientCard() => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const Text('Rate the client', style: TextStyle(fontWeight: FontWeight.w600)),
          Row(
            mainAxisAlignment: MainAxisAlignment.center,
            children: List.generate(5, (index) => IconButton(
              onPressed: _busy ? null : () => setState(() => _clientRatingStars = index + 1),
              icon: Icon(index < _clientRatingStars ? Icons.star : Icons.star_border, color: Colors.amber),
              tooltip: '${index + 1} stars',
            )),
          ),
          TextField(
            controller: _clientReviewController,
            maxLength: 2000,
            maxLines: 3,
            decoration: const InputDecoration(labelText: 'Review (optional)'),
          ),
          FilledButton(
            onPressed: _busy ? null : _rateCompletedClient,
            child: Text(_busy ? 'Submitting…' : 'Submit client rating'),
          ),
        ],
      ),
    ),
  );

  Widget _signupCard() => Card(
    child: Padding(
      padding: const EdgeInsets.all(16),
      child: Form(
        key: _signupFormKey,
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            const Text('Nurse onboarding', style: TextStyle(fontWeight: FontWeight.w600)),
            const SizedBox(height: 8),
            _signupField(_displayNameController, 'Full name'),
            _signupField(_cadreController, 'Nursing cadre'),
            _signupField(_credentialController, 'N&MC credential number'),
            _signupField(_phoneController, 'Phone number'),
            _signupField(_skillsController, 'Skills (comma separated, e.g. wound_care)'),
            FilledButton(
              onPressed: _busy ? null : _submitSignup,
              child: Text(_busy ? 'Submitting…' : 'Submit for verification'),
            ),
          ],
        ),
      ),
    ),
  );

  Widget _signupField(TextEditingController controller, String label) => Padding(
    padding: const EdgeInsets.only(bottom: 10),
    child: TextFormField(
      controller: controller,
      decoration: InputDecoration(labelText: label),
      validator: (value) => value == null || value.trim().isEmpty
          ? 'This field is required.'
          : null,
    ),
  );

  Widget _offerCard() {
    final offer = _offer!;
    final expiry = DateTime.tryParse(offer['expiresAt']?.toString() ?? '');
    final secondsLeft = expiry == null
        ? 0
        : expiry.difference(DateTime.now()).inSeconds.clamp(0, 999);
    final earnings = (offer['nurseEarningMinor'] as num? ?? 0).toInt() / 100;
    return Card(
      color: const Color(0xFFE8F5EE),
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              'LIVE VISIT OFFER · ${secondsLeft}s',
              style: const TextStyle(fontWeight: FontWeight.bold),
            ),
            const SizedBox(height: 12),
            Text(
              offer['serviceLabel']?.toString() ?? 'Home visit',
              style: Theme.of(context).textTheme.titleLarge,
            ),
            Text('Area: ${offer['generalArea'] ?? 'Not specified'}'),
            Text(
              'Estimated travel: ${offer['estimatedTravelMinutes'] ?? '—'} minutes',
            ),
            Text(
              'Estimated nurse earnings: GH₵ ${earnings.toStringAsFixed(2)}',
            ),
            const SizedBox(height: 16),
            Row(
              children: [
                Expanded(
                  child: FilledButton(
                    onPressed: _busy ? null : _acceptOffer,
                    child: const Text('Accept'),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: OutlinedButton(
                    onPressed: _busy ? null : _declineOffer,
                    child: const Text('Decline'),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }

  Widget _visitCard(Map<String, dynamic> visit, Map<String, dynamic> details) {
    final status = visit['status'] as String? ?? 'ASSIGNED';
    return Card(
      child: Padding(
        padding: const EdgeInsets.all(18),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              'Active visit · ${status.replaceAll('_', ' ')}',
              style: Theme.of(context).textTheme.titleLarge,
            ),
            const SizedBox(height: 8),
            Text('Patient: ${details['recipientDisplayName'] ?? '—'}'),
            Text('Landmark: ${details['landmark'] ?? '—'}'),
            if (details['accessInstructions']?.toString().isNotEmpty == true)
              Text('Access: ${details['accessInstructions']}'),
            if (status == 'ASSIGNED') ...[
              const SizedBox(height: 16),
              TextField(
                controller: _pinController,
                keyboardType: TextInputType.number,
                maxLength: 4,
                decoration: const InputDecoration(
                  labelText: 'Client Visit PIN',
                ),
              ),
              FilledButton(
                onPressed: _busy ? null : _checkIn,
                child: const Text('Verify PIN and start visit'),
              ),
            ] else if (status == 'IN_PROGRESS') ...[
              const SizedBox(height: 16),
              TextField(
                controller: _procedureController,
                minLines: 2,
                maxLines: 4,
                decoration: const InputDecoration(
                  labelText: 'Procedure summary',
                ),
              ),
              const SizedBox(height: 10),
              TextField(
                controller: _observationsController,
                minLines: 2,
                maxLines: 4,
                decoration: const InputDecoration(
                  labelText: 'Patient observations',
                ),
              ),
              const SizedBox(height: 10),
              Row(
                children: [
                  Expanded(
                    child: TextField(
                      controller: _bloodPressureController,
                      decoration: const InputDecoration(
                        labelText: 'Blood pressure',
                      ),
                    ),
                  ),
                  const SizedBox(width: 10),
                  Expanded(
                    child: TextField(
                      controller: _heartRateController,
                      keyboardType: TextInputType.number,
                      decoration: const InputDecoration(
                        labelText: 'Heart rate (BPM)',
                      ),
                    ),
                  ),
                ],
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Clinical escalation required'),
                value: _escalationRequired,
                onChanged: (value) =>
                    setState(() => _escalationRequired = value),
              ),
              FilledButton(
                onPressed: _busy ? null : _completeVisit,
                child: const Text('Submit checklist and complete visit'),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _MessageCard extends StatelessWidget {
  const _MessageCard({required this.message, this.isError = false});

  final String message;
  final bool isError;

  @override
  Widget build(BuildContext context) {
    return Card(
      color: isError ? const Color(0xFFFFEBEE) : const Color(0xFFE8F5EE),
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Text(
          message,
          style: TextStyle(color: isError ? const Color(0xFFB91C1C) : null),
        ),
      ),
    );
  }
}
