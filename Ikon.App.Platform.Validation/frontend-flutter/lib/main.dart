import 'dart:async';

import 'package:flutter/material.dart';
import 'package:ikon_sdk/ikon_sdk.dart';

Future<void> main() async {
  WidgetsFlutterBinding.ensureInitialized();
  // The app's colours from its last run, for the screens shown before it connects
  await IkonMaterialTheme.restore();
  runApp(const IkonFlutterApp());
}

/// Connection configuration injected at build time via `--dart-define`.
///
/// In local development no identity is injected, so [isDeployed] is false and
/// the app auto-discovers the local IKON server (the host launches the Flutter
/// frontend with `--dart-define=IKON_PORT=<port>`). Sign-in then runs against that
/// server with `IkonNativeSignIn.local`: the same screens and reconnect, with any
/// email address signing in as a test user. When Studio's Devices tab runs
/// the frontend on a phone or simulator, the launch carries `IKON_CONNECT_URL`
/// instead, and `IkonClient.connectLocal` joins the preview that URL names.
///
/// When bundled with `ikon bundle --flutter-*`, the tool injects the
/// app identity, server host and sign-in methods as dart-defines, so
/// [isDeployed] is true and the app connects to its deployed version. Bundled for
/// the app's own server outside IKON's cloud, the build carries that server's
/// address instead, and the app connects and signs in through it.
class IkonAppConfig {
  static const String serverUrl = String.fromEnvironment('IKON_SERVER_URL');
  static const String serverHost = String.fromEnvironment('IKON_SERVER_HOST', defaultValue: 'localhost');
  static const int port = int.fromEnvironment('IKON_PORT');
  static const String spaceId = String.fromEnvironment('IKON_SPACE_ID');
  static const String authUrl = String.fromEnvironment('IKON_AUTH_URL');
  static const String authMethods = String.fromEnvironment('IKON_AUTH_METHODS');
  static const bool requireSignIn = bool.fromEnvironment('IKON_AUTH_REQUIRE_SIGN_IN');

  /// Local dev only: the developer's backend user id — the Flutter counterpart of the web
  /// dev server's auto-login; without it a sign-in-gated app enters as a synthetic user and
  /// never gets past its gate. Injected at launch; ignored when deployed.
  static const String devUserId = String.fromEnvironment('IKON_DEV_USER_ID');

  /// The app's name, `[Target] Name` in ikon-config.toml, which the IKON tool passes in when it builds
  /// or runs the app. To name the app differently here, put your own text in `MaterialApp(title:)`.
  static const String appName = String.fromEnvironment('IKON_APP_NAME');

  /// Also play and capture over a WebRTC peer, as an app that enables it does. Off unless
  /// injected, so the frontend keeps checking the protocol-channel path it ships with; the WebRTC
  /// chaos battery turns it on to put the Dart peer through its faults.
  static const bool webRTCMedia = bool.fromEnvironment('IKON_WEBRTC_MEDIA');

  static bool get isDeployed => spaceId.isNotEmpty;

  static bool get isAppServer => serverUrl.isNotEmpty;

  /// Names this app's kept start-up screen: one per deployed app, app server or local server.
  static String get snapshotKey => isAppServer ? 'server:$serverUrl' : (isDeployed ? spaceId : 'local:$serverHost:$port');
}

final GlobalKey<NavigatorState> navigatorKey = GlobalKey<NavigatorState>();

class IkonFlutterApp extends StatelessWidget {
  const IkonFlutterApp({super.key});

  @override
  Widget build(BuildContext context) {
    // The IKON theme in the app's own colours, which the server sends as the app connects. Light or
    // dark follows the app's theme switch, or the device's setting while the app has set none. The
    // SDK's own screens use it too.
    return ListenableBuilder(
      listenable: IkonMaterialTheme.changes,
      builder: (context, _) => MaterialApp(
        title: IkonAppConfig.appName,
        navigatorKey: navigatorKey,
        debugShowCheckedModeBanner: false,
        theme: IkonMaterialTheme.data(Brightness.light),
        darkTheme: IkonMaterialTheme.data(Brightness.dark),
        themeMode: IkonMaterialTheme.mode,
        // Status and navigation bar icons that read on the page colour
        builder: (context, child) => IkonSystemBars(child: child!),
        home: const IkonAppScreen(),
      ),
    );
  }
}

class IkonAppScreen extends StatefulWidget {
  const IkonAppScreen({super.key});

  @override
  State<IkonAppScreen> createState() => _IkonAppScreenState();
}

class _IkonAppScreenState extends State<IkonAppScreen> {
  IkonClient? _client;
  IkonUiCore? _uiCore;
  IkonAudioPlayback? _audioPlayback;
  IkonAudioCapture? _audioCapture;
  IkonMediaManager? _mediaManager;
  late final IkonNativeSignIn _signIn;
  IkonConnectionState _connectionState = IkonConnectionState.idle;
  bool _failed = false;
  // Shown on the failure screen, so a validation run that cannot connect says why
  String? _failure;
  bool _needsSignIn = false;
  // The app is for young users and the signed-in person has not given their age yet
  bool _needsAge = false;
  bool _showSlowConnect = false;
  IkonLiveSnapshot? _startScreen;
  Timer? _slowConnectTimer;
  final IkonDeepLinks _deepLinks = IkonDeepLinks();

  @override
  void initState() {
    super.initState();
    IkonLiveSnapshot.load(IkonAppConfig.snapshotKey).then((snapshot) {
      if (mounted && snapshot != null && _uiCore == null) {
        setState(() => _startScreen = snapshot);
      }
    });

    final methods = IkonAppConfig.authMethods.split(',').where((m) => m.isNotEmpty).toList();
    _signIn = IkonAppConfig.isAppServer
        ? IkonNativeSignIn.appServer(
            serverUrl: IkonAppConfig.serverUrl,
            methods: methods,
            navigatorKey: navigatorKey,
            onIdentityChanged: _reconnect,
          )
        : IkonAppConfig.isDeployed
        ? IkonNativeSignIn(
            serverHost: IkonAppConfig.serverHost,
            spaceId: IkonAppConfig.spaceId,
            authUrl: IkonAppConfig.authUrl,
            methods: methods,
            navigatorKey: navigatorKey,
            onIdentityChanged: _reconnect,
          )
        : IkonNativeSignIn.local(
            host: IkonAppConfig.serverHost,
            port: IkonAppConfig.port,
            devUserId: IkonAppConfig.devUserId,
            methods: methods,
            navigatorKey: navigatorKey,
            onIdentityChanged: _reconnect,
          );

    _deepLinks.start().whenComplete(() {
      if (mounted) _connect();
    });
  }

  void _manageSlowConnect() {
    if (_connectionState == IkonConnectionState.connected) {
      _slowConnectTimer?.cancel();
      _slowConnectTimer = null;
      if (_showSlowConnect && mounted) {
        setState(() => _showSlowConnect = false);
      }
    } else if (_slowConnectTimer == null && !_showSlowConnect) {
      _slowConnectTimer = Timer(const Duration(seconds: 5), () {
        if (mounted) setState(() => _showSlowConnect = true);
      });
    }
  }

  Future<void> _connect() async {
    final signIn = _signIn;

    // A test link that opened the app lets its tester in as a guest, so the app skips the sign-in screen
    if (IkonAppConfig.requireSignIn && signIn.supportedMethods.isNotEmpty && IkonNavigation.instance.linkedTestLink == null && await signIn.storedToken() == null) {
      if (mounted) setState(() => _needsSignIn = true);
      return;
    }

    setState(() {
      _connectionState = IkonConnectionState.connecting;
      _failed = false;
      _failure = null;
      _needsSignIn = false;
    });
    _manageSlowConnect();

    const maxAttempts = 4;
    for (var attempt = 1; attempt <= maxAttempts; attempt++) {
      try {
        final client = await signIn.connect();

        signIn.register(client);

        client.onStateChange.listen((state) {
          if (mounted) {
            setState(() => _connectionState = state);
            _manageSlowConnect();
          }
        });

        _client = client;
        _uiCore = IkonUiCore(client);
        _audioPlayback = enableIkonAudioPlayback(client);
        _audioCapture = enableIkonAudioCapture(client);
        _mediaManager = IkonMediaManager(
          audioPlayback: _audioPlayback,
          audioCapture: _audioCapture,
          webRTCMedia: IkonAppConfig.webRTCMedia ? enableIkonWebRTCMedia(client) : null,
        );

        if (mounted) {
          setState(() {
            _connectionState = IkonConnectionState.connected;
            _startScreen = null;
          });
        }
        return;
      } on IkonSignInRequiredException {
        if (mounted) setState(() => _needsSignIn = true);
        return;
      } on IkonAgeCheckRequiredException {
        if (mounted) setState(() => _needsAge = true);
        return;
      } catch (e) {
        final isFinal = e is IkonAuthRejectedException || e is SpaceNotFoundException || e is SessionNotFoundException || e is SdkUpgradeRequiredException || e is AppUpgradeRequiredException;

        if (isFinal || attempt >= maxAttempts) {
          debugPrint('Could not connect after $attempt attempt(s): $e');
          if (mounted) {
            setState(() {
              _connectionState = IkonConnectionState.offlineError;
              _failed = true;
              _failure = e.toString();
            });
          }
          return;
        }
        await Future<void>.delayed(Duration(seconds: attempt * 2));
      }
    }
  }

  Future<void> _reconnect() async {
    _disposeConnection();
    _startScreen = null;
    if (mounted) {
      setState(() => _connectionState = IkonConnectionState.idle);
      await WidgetsBinding.instance.endOfFrame;
    }
    await IkonLiveSnapshot.clear(IkonAppConfig.snapshotKey);
    await _connect();
  }

  void _disposeConnection() {
    _audioCapture?.dispose();
    _audioPlayback?.dispose();
    _uiCore?.dispose();
    _client?.dispose();
    _audioCapture = null;
    _audioPlayback = null;
    _uiCore = null;
    _client = null;
    _mediaManager = null;
  }

  @override
  void dispose() {
    _slowConnectTimer?.cancel();
    _deepLinks.stop();
    _disposeConnection();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context);

    if (_needsAge) {
      return IkonAgeCheckScreen(
        signIn: _signIn,
        onConfirmed: () {
          setState(() => _needsAge = false);
          _reconnect();
        },
      );
    }

    if (_needsSignIn) {
      return IkonSignInChooser(
        methods: _signIn.supportedMethods,
        canClose: false,
        onChosen: (method) => _signIn.signInWith(method),
      );
    }

    if (_failed) {
      return Scaffold(
        body: SafeArea(
          child: Center(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(32),
              child: ConstrainedBox(
                constraints: const BoxConstraints(maxWidth: 360),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Container(
                      width: 64,
                      height: 64,
                      decoration: BoxDecoration(color: theme.colorScheme.surfaceContainerHighest, shape: BoxShape.circle),
                      child: Icon(lucideIcon('wifi-off'), size: 28, color: theme.colorScheme.onSurfaceVariant),
                    ),
                    const SizedBox(height: 20),
                    Text("Couldn't connect", style: theme.textTheme.titleLarge, textAlign: TextAlign.center),
                    const SizedBox(height: 8),
                    Text(_failure ?? 'Check your connection and try again.', style: theme.textTheme.bodyMedium, textAlign: TextAlign.center),
                    const SizedBox(height: 24),
                    FilledButton(onPressed: _connect, child: const Text('Try again')),
                  ],
                ),
              ),
            ),
          ),
        ),
      );
    }

    if (_connectionState != IkonConnectionState.connected || _uiCore == null) {
      final startScreen = _startScreen;
      if (startScreen != null) {
        return Scaffold(
          body: SafeArea(
            child: Stack(
              children: [
                IkonSnapshotView(snapshot: startScreen),
                if (_showSlowConnect)
                  const Positioned(
                    left: 0,
                    right: 0,
                    bottom: 24,
                    child: Center(child: SizedBox(width: 24, height: 24, child: CircularProgressIndicator(strokeWidth: 2.5))),
                  ),
              ],
            ),
          ),
        );
      }

      if (!_showSlowConnect) {
        return const Scaffold();
      }
      return const Scaffold(
        body: Center(child: SizedBox(width: 28, height: 28, child: CircularProgressIndicator(strokeWidth: 2.5))),
      );
    }

    return IkonPageScaffold(
      child: IkonPlatformOverlay(
        client: _client!,
        uiCore: _uiCore!,
        mediaManager: _mediaManager,
        child: IkonParallaxView(
          uiCore: _uiCore!,
          client: _client,
          liveSnapshotKey: IkonAppConfig.snapshotKey,
          mediaManager: _mediaManager,
        ),
      ),
    );
  }
}
