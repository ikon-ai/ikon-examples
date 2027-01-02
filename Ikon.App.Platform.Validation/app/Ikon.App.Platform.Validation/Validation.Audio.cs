public partial class Validation
{
    private static readonly string[] EffectTypes =
    [
        "Delay",
        "Reverb",
        "Chorus",
        "Tremolo",
        "BitCrusher",
        "Saturation",
        "RobotVoice",
        "Telephone"
    ];

    private void RenderAudioSection(UIView view)
    {
        view.Column([Layout.Column.Lg], content: view =>
        {
            // Audio Metrics
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Audio Metrics");

                view.Column([Layout.Column.Sm], content: view =>
                {
                    view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                    {
                        view.Text([Text.BodyStrong, "w-32"], "Streams");
                        view.Text([Text.Body], _audioStreamCount.Value.ToString());
                    });
                    view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                    {
                        view.Text([Text.BodyStrong, "w-32"], "CPU");
                        view.Text([Text.Body], $"{_audioCpuUsagePercent.Value:F1}%");
                    });
                    view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                    {
                        view.Text([Text.BodyStrong, "w-32"], "IPD");
                        view.Text([Text.Body], $"{_audioMinIpdMs.Value:F1} / {_audioAvgIpdMs.Value:F1} / {_audioMaxIpdMs.Value:F1} ms (min/avg/max)");
                    });
                    view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                    {
                        view.Text([Text.BodyStrong, "w-32"], "Jitter");
                        view.Text([Text.Body], $"{_audioJitterMs.Value:F2} ms");
                    });
                });
            });

            // Audio Sources
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Audio Sources");

                view.Column([Layout.Column.Md], content: view =>
                {
                    // Sine Wave
                    view.Text([Text.BodyStrong, "mb-2"], $"Sine Wave ({_sineWaveIds.Value.Count})");
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Button([Button.PrimaryMd],
                            text: "Add Sine Wave",
                            onClick: async () =>
                            {
                                var source = new SineWaveSource(_sineWaveIds.Value.Count);
                                var streamId = AudioGenerator.AddSource(source);
                                _sineWaveIds.Add(streamId);
                            });

                        view.Button([Button.ErrorMd],
                            text: "Remove",
                            onClick: async () =>
                            {
                                if (_sineWaveIds.Value.Count > 0)
                                {
                                    var streamId = _sineWaveIds.Value[^1];
                                    _sineWaveIds.RemoveAt(_sineWaveIds.Value.Count - 1);
                                    AudioGenerator.RemoveSource(streamId);
                                }
                            });
                    });

                    // Drum Machine
                    view.Text([Text.BodyStrong, "mb-2"], $"Drum Machine ({_drumMachineIds.Value.Count})");
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Button([Button.PrimaryMd],
                            text: "Add Drum Machine",
                            onClick: async () =>
                            {
                                double bpm = 120 + _drumMachineIds.Value.Count * 10;
                                var source = new DrumMachineSource(bpm);
                                var streamId = AudioGenerator.AddSource(source);
                                _drumMachineIds.Add(streamId);
                            });

                        view.Button([Button.ErrorMd],
                            text: "Remove",
                            onClick: async () =>
                            {
                                if (_drumMachineIds.Value.Count > 0)
                                {
                                    var streamId = _drumMachineIds.Value[^1];
                                    _drumMachineIds.RemoveAt(_drumMachineIds.Value.Count - 1);
                                    AudioGenerator.RemoveSource(streamId);
                                }
                            });
                    });

                    // Moog Synth
                    view.Text([Text.BodyStrong, "mb-2"], $"Moog Synth ({_moogSynthIds.Value.Count})");
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Button([Button.PrimaryMd],
                            text: "Add Synth",
                            onClick: async () =>
                            {
                                var patch = Patches[_moogSynthIds.Value.Count % Patches.Length];
                                var source = new MoogSynthSource(patch);

                                if (_generativeMode.Value)
                                {
                                    source.SetSequencerMode(SequencerMode.Generative);
                                }

                                var streamId = AudioGenerator.AddSource(source);
                                _moogSynthIds.Add(streamId);
                                UpdateSynthInfo();
                            });

                        view.Button([Button.ErrorMd],
                            text: "Remove",
                            onClick: async () =>
                            {
                                if (_moogSynthIds.Value.Count > 0)
                                {
                                    var streamId = _moogSynthIds.Value[^1];
                                    _moogSynthIds.RemoveAt(_moogSynthIds.Value.Count - 1);
                                    AudioGenerator.RemoveSource(streamId);
                                    UpdateSynthInfo();
                                }
                            });
                    });

                    // Synth Controls
                    if (_moogSynthIds.Value.Count > 0)
                    {
                        view.Text([Text.Caption, "mb-2"], $"Patch: {_currentPatch.Value} | Pattern: {_currentPattern.Value}");
                        view.Row([Layout.Row.Md, "flex-wrap mb-2"], content: view =>
                        {
                            view.Button([Button.PrimaryMd],
                                text: "Next Patch",
                                onClick: async () => CycleSynthPatch());

                            view.Button([Button.PrimaryMd],
                                text: "Next Pattern",
                                onClick: async () => CycleSynthPattern());

                            view.Button(
                                [_generativeMode.Value ? Button.PrimaryMd : Button.OutlineMd],
                                text: _generativeMode.Value ? "Generative Mode" : "Pattern Mode",
                                onClick: async () =>
                                {
                                    _generativeMode.Value = !_generativeMode.Value;
                                    SetSynthMode(_generativeMode.Value ? SequencerMode.Generative : SequencerMode.Pattern);
                                });
                        });
                    }
                });
            });

            // Audio Effects
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Audio Effects");

                view.Column([Layout.Column.Md], content: view =>
                {
                    view.Text([Text.BodyStrong, "mb-2"], $"Active Effects ({_activeEffects.Value.Count})");
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        foreach (var effectType in EffectTypes)
                        {
                            view.Button([Button.PrimarySm],
                                text: effectType,
                                onClick: async () => AddEffect(effectType));
                        }
                    });

                    view.Button([Button.ErrorMd],
                        text: "Clear All Effects",
                        onClick: async () => ClearAllEffects());

                    if (_activeEffects.Value.Count > 0)
                    {
                        view.Separator([Separator.Horizontal, "my-4"]);

                        for (int i = 0; i < _activeEffects.Value.Count; i++)
                        {
                            var index = i;
                            var entry = _activeEffects.Value[i];
                            view.Box([Card.Elevated, "p-4 mb-2"], content: view =>
                            {
                                view.Row([Card.HeaderRow], content: view =>
                                {
                                    view.Text([Text.BodyStrong], entry.EffectType);
                                    view.Button([Button.ErrorMd],
                                        text: "Remove",
                                        onClick: async () => RemoveEffect(index));
                                });
                                RenderEffectParams(view, entry, index);
                            });
                        }
                    }
                });
            });

            // Audio Recording
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Audio Recording & Echo");

                view.Column([Layout.Column.Md], content: view =>
                {
                    var micDevices = _availableDevices.Value
                        .Where(d => d.Kind == ClientMediaDeviceKind.AudioInput && !string.IsNullOrEmpty(d.DeviceId) && d.DeviceId != "default" && d.DeviceId != "communications")
                        .Select(d => new SelectOption(d.DeviceId, string.IsNullOrEmpty(d.Label) ? "Microphone" : d.Label))
                        .ToArray();
                    var micOptions = new[] { new SelectOption("default", "Default") }.Concat(micDevices).ToArray();

                    view.Row([Layout.Row.Md, "flex-wrap mb-4 items-end"], content: view =>
                    {
                        view.Column(["flex-1 min-w-[200px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Microphone");
                            view.Select(
                                ariaLabel: "Microphone",
                                value: _selectedMicrophoneId.Value,
                                options: micOptions,
                                disabled: _devicesLoading.Value,
                                onValueChange: async v => _selectedMicrophoneId.Value = v);
                        });
                        view.Button([Button.OutlineMd, Button.Icon],
                            disabled: _devicesLoading.Value,
                            onClick: async () =>
                            {
                                var clientScope = ReactiveScope.TryGet<ClientScope>();

                                if (clientScope != null)
                                {
                                    await RefreshDevicesAsync(clientScope.Value.Id);
                                }
                            },
                            ariaLabel: "Refresh microphones",
                            content: v => v.Icon([Icon.Default], name: "refresh-cw"));
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Bitrate (Kbps)");
                            view.TextField([Input.Default], ariaLabel: "Bitrate (Kbps)", value: _audioBitrate.Value, type: "number", step: "1", min: "8",
                                onValueChange: async v => _audioBitrate.Value = v);
                        });
                    });

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                        {
                            view.Switch(
                                [Switch.Default],
                                value: _audioEchoCancellation.Value,
                                onValueChange: value =>
                                {
                                    _audioEchoCancellation.Value = value;
                                    return Task.CompletedTask;
                                },
                                content: view => view.SwitchThumb([Switch.Thumb]),
                                label: "Echo Cancellation");
                        });

                        view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                        {
                            view.Switch(
                                [Switch.Default],
                                value: _audioNoiseSuppression.Value,
                                onValueChange: value =>
                                {
                                    _audioNoiseSuppression.Value = value;
                                    return Task.CompletedTask;
                                },
                                content: view => view.SwitchThumb([Switch.Thumb]),
                                label: "Noise Suppression");
                        });

                        view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                        {
                            view.Switch(
                                [Switch.Default],
                                value: _audioAutoGainControl.Value,
                                onValueChange: value =>
                                {
                                    _audioAutoGainControl.Value = value;
                                    return Task.CompletedTask;
                                },
                                content: view => view.SwitchThumb([Switch.Thumb]),
                                label: "Auto Gain Control");
                        });
                    });

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.CaptureButton(
                            [Button.PrimaryMd, MicButton.States],
                            kind: MediaCaptureKind.Audio,
                            text: "Hold to Record",
                            captureMode: MediaCaptureButtonMode.Hold,
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = _audioAutoGainControl.Value,
                                NoiseSuppression = _audioNoiseSuppression.Value,
                                EchoCancellation = _audioEchoCancellation.Value,
                                Bitrate = ParseBitrateKbps(_audioBitrate.Value),
                                DeviceId = GetSelectedDeviceId(_selectedMicrophoneId.Value),
                            },
                            onCaptureStart: async e => _isAudioHoldRecording.Value = true,
                            onCaptureStop: async e => _isAudioHoldRecording.Value = false);

                        view.CaptureButton(
                            [Button.PrimaryMd, Button.Icon, MicButton.States],
                            kind: MediaCaptureKind.Audio,
                            text: "Hold to Record",
                            captureMode: MediaCaptureButtonMode.Hold,
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = _audioAutoGainControl.Value,
                                NoiseSuppression = _audioNoiseSuppression.Value,
                                EchoCancellation = _audioEchoCancellation.Value,
                                Bitrate = ParseBitrateKbps(_audioBitrate.Value),
                                DeviceId = GetSelectedDeviceId(_selectedMicrophoneId.Value),
                            },
                            onCaptureStart: async e => _isAudioHoldRecording.Value = true,
                            onCaptureStop: async e => _isAudioHoldRecording.Value = false,
                            content: v => v.Icon([Icon.Default], name: "mic"));

                        view.CaptureButton(
                            [Button.PrimaryMd, MicButton.States],
                            kind: MediaCaptureKind.Audio,
                            text: "Toggle Record",
                            captureMode: MediaCaptureButtonMode.Toggle,
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = _audioAutoGainControl.Value,
                                NoiseSuppression = _audioNoiseSuppression.Value,
                                EchoCancellation = _audioEchoCancellation.Value,
                                Bitrate = ParseBitrateKbps(_audioBitrate.Value),
                                DeviceId = GetSelectedDeviceId(_selectedMicrophoneId.Value),
                            },
                            onCaptureStart: async e => _isAudioToggleRecording.Value = true,
                            onCaptureStop: async e => _isAudioToggleRecording.Value = false);

                        view.CaptureButton(
                            [Button.OutlineMd, Button.Icon, MicButton.States],
                            kind: MediaCaptureKind.Audio,
                            text: "Toggle Record",
                            captureMode: MediaCaptureButtonMode.Toggle,
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = _audioAutoGainControl.Value,
                                NoiseSuppression = _audioNoiseSuppression.Value,
                                EchoCancellation = _audioEchoCancellation.Value,
                                Bitrate = ParseBitrateKbps(_audioBitrate.Value),
                                DeviceId = GetSelectedDeviceId(_selectedMicrophoneId.Value),
                            },
                            onCaptureStart: async e => _isAudioToggleRecording.Value = true,
                            onCaptureStop: async e => _isAudioToggleRecording.Value = false,
                            content: v => v.Icon([Icon.Default], name: "circle"));
                    });

                    // What the SERVER observed. The buttons above colour themselves from the
                    // client-stamped capture state, so this line is the only thing that proves the
                    // onCaptureStart/onCaptureStop bridge fired at all — which is this app's job.
                    view.Text([Text.Caption, "mb-4"],
                        text: $"Server observed — hold: {(_isAudioHoldRecording.Value ? "recording" : "idle")}, "
                            + $"toggle: {(_isAudioToggleRecording.Value ? "recording" : "idle")}, "
                            + $"push-to-talk: {(_isPushToTalkRecording.Value ? "recording" : "idle")}");

                    view.Row([Layout.Row.Md, "flex-wrap mb-4 items-center"], content: view =>
                    {
                        view.PushToTalkButton(
                            style: [Button.PrimaryMd, MicButton.States],
                            text: "Hold to Record (Easy)",
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = _audioAutoGainControl.Value,
                                NoiseSuppression = _audioNoiseSuppression.Value,
                                EchoCancellation = _audioEchoCancellation.Value,
                                Bitrate = ParseBitrateKbps(_audioBitrate.Value),
                                DeviceId = GetSelectedDeviceId(_selectedMicrophoneId.Value),
                            },
                            onCaptureStart: async e => _isPushToTalkRecording.Value = true,
                            onCaptureStop: async e => _isPushToTalkRecording.Value = false,
                            onPermissionChanged: async e => _lastMicPermission.Value = e.State.ToString());

                        if (!string.IsNullOrEmpty(_lastMicPermission.Value))
                        {
                            view.Text([Text.Caption], $"Mic permission: {_lastMicPermission.Value}");
                        }

                        if (!string.IsNullOrEmpty(_lastSpeechRecognized.Value))
                        {
                            view.Text([Text.Caption], _lastSpeechRecognized.Value);
                        }
                    });

                    view.Row([Layout.Row.InlineCenter, "mb-4 flex-wrap"], content: view =>
                    {
                        view.Switch(
                            [Switch.Default],
                            value: _audioPlaybackEnabled.Value,
                            onValueChange: value =>
                            {
#pragma warning disable IKON019 // the instance-wide audio input handler reads this switch for every incoming stream, outside any client scope
                                _audioPlaybackEnabled.Value = value;
#pragma warning restore IKON019
                                return Task.CompletedTask;
                            },
                            content: view => view.SwitchThumb([Switch.Thumb]),
                            label: "Echo Playback");
                    });

                    // Voice Effects
                    view.Text([Text.BodyStrong, "mb-2"], $"Voice Effects ({_voiceEffects.Value.Count})");
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        foreach (var effectType in EffectTypes)
                        {
                            view.Button([Button.PrimarySm],
                                text: effectType,
                                onClick: async () => AddVoiceEffect(effectType));
                        }
                    });

                    view.Button([Button.ErrorMd],
                        text: "Clear Voice Effects",
                        onClick: async () => ClearVoiceEffects());

                    if (_voiceEffects.Value.Count > 0)
                    {
                        view.Separator([Separator.Horizontal, "my-4"]);

                        for (int i = 0; i < _voiceEffects.Value.Count; i++)
                        {
                            var index = i;
                            var entry = _voiceEffects.Value[i];
                            view.Box([Card.Elevated, "p-4 mb-2"], content: view =>
                            {
                                view.Row([Card.HeaderRow], content: view =>
                                {
                                    view.Text([Text.BodyStrong], entry.EffectType);
                                    view.Button([Button.ErrorMd],
                                        text: "Remove",
                                        onClick: async () => RemoveVoiceEffect(index));
                                });
                                RenderVoiceEffectParams(view, entry, index);
                            });
                        }
                    }
                });
            });

            RenderAudioMixerSection(view);

            // Sound Functions
            view.Box([Card.Default, "p-6"], content: view =>
            {
                var clientSessionId = ReactiveScope.ClientId;

                view.Text([Text.H2, "mb-4"], "Sound Functions");

                view.Column([Layout.Column.Md], content: view =>
                {
                    view.Text([Text.BodyStrong, "mb-2"], $"Last Playback ID: {_lastSoundPlaybackId.Value}");
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Button([Button.PrimaryMd],
                            text: "Play from byte[]",
                            onClick: async () => await PlayTestSoundAsync(clientSessionId, "byte[]", 1.0f, async () =>
                            {
                                var soundData = await app.Files.Private.ReadBytesAsync("whoosh.mp3");
                                return await Audio.CreateSoundAsync(soundData, "audio/mpeg");
                            }));

                        view.Button([Button.PrimaryMd],
                            text: "Play from data URL",
                            onClick: async () => await PlayTestSoundAsync(clientSessionId, "data URL", 0.8f, async () =>
                            {
                                var soundData = await app.Files.Private.ReadBytesAsync("whoosh.mp3");
                                var dataUrl = $"data:audio/mpeg;base64,{Convert.ToBase64String(soundData)}";
                                var mimeType = dataUrl[5..dataUrl.IndexOf(';')];
                                var decoded = Convert.FromBase64String(dataUrl[(dataUrl.IndexOf(',') + 1)..]);
                                return await Audio.CreateSoundAsync(decoded, mimeType);
                            }));

                        // The server cannot read the app's public/ files (in the cloud they ship with the
                        // frontend), so the sound is fetched from the URL the frontend serves it at.
                        view.Button([Button.PrimaryMd],
                            text: "Play from URL",
                            onClick: async () => await PlayTestSoundAsync(clientSessionId, "URL", 0.6f, async () =>
                            {
                                var url = new Uri(new Uri(app.PublicUrl), "/test-media/chime.wav");
                                return await Audio.CreateSoundAsync(url);
                            }));

                        view.Button([Button.ErrorMd],
                            text: "Stop Sound",
                            onClick: async () =>
                            {
                                if (_lastSoundPlayback is { } playback)
                                {
                                    _soundToastMessage.Value = playback.IsEnded ? $"Already ended: {playback.Id}" : $"Stopped: {playback.Id}";
                                    playback.Stop();
                                    _lastSoundPlayback = null;
                                    _lastSoundPlaybackId.Value = "(no sound playing)";
                                }
                                else
                                {
                                    _soundToastMessage.Value = "No sound to stop";
                                }

                                _soundToastOpen.Value = true;
                            });
                    });

                });

                view.Toast(
                    viewportStyle: [Toast.ViewportBottomCenter],
                    open: _soundToastOpen.Value,
                    onOpenChange: async open => _soundToastOpen.Value = open,
                    durationMs: 3000,
                    toastStyle: [Toast.Base],
                    title: "Sound",
                    titleStyle: [Toast.Title],
                    description: _soundToastMessage.Value,
                    descriptionStyle: [Toast.Description],
                    showClose: true,
                    closeStyle: [Toast.Close]);
            });


            RenderMediaCountersSection(view);
        });
    }

    private async Task PlayTestSoundAsync(int clientSessionId, string source, float volume, Func<Task<AudioSound>> createSound)
    {
        try
        {
            var sound = await createSound();
            var playback = Audio.Play(MediaTargets.To(clientSessionId), sound, new PlayOptions { Volume = volume });
            _lastSoundPlayback = playback;
            _lastSoundPlaybackId.Value = playback.Id;
            _soundToastMessage.Value = $"Playing from {source}: {playback.Id}";
            _soundToastOpen.Value = true;

            if (await playback.Completion is AudioPlaybackOutcome.Failed or AudioPlaybackOutcome.NoListeners)
            {
                _lastSoundPlaybackId.Value = "(failed)";
                _soundToastMessage.Value = $"The browser did not play the sound from {source}: {playback.Id}";
                _soundToastOpen.Value = true;
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or HttpRequestException or IOException or FormatException)
        {
            // Reported in the toast: this check is a button a person presses and reads.
            _lastSoundPlaybackId.Value = "(failed)";
            _soundToastMessage.Value = $"Failed to play sound from {source}: {ex.Message}";
            _soundToastOpen.Value = true;
        }
    }

    private void RenderEffectParams(UIView view, EffectEntry entry, int index)
    {
        foreach (var param in entry.Params)
        {
            var paramKey = param.Key;
            view.Row([FormField.ParamRow], content: view =>
            {
                view.Text([Text.Caption, "w-20"], paramKey);
                view.TextField(
                    [Input.Default, "w-24"],
                    ariaLabel: paramKey,
                    value: param.Value.Value.ToString("F2"),
                    type: "number",
                    onValueChange: value =>
                    {
                        if (float.TryParse(value, out var v))
                        {
                            UpdateEffectParam(index, paramKey, v);
                        }

                        return Task.CompletedTask;
                    });
            });
        }
    }

    private void RenderVoiceEffectParams(UIView view, EffectEntry entry, int index)
    {
        foreach (var param in entry.Params)
        {
            var paramKey = param.Key;
            view.Row([FormField.ParamRow], content: view =>
            {
                view.Text([Text.Caption, "w-20"], paramKey);
                view.TextField(
                    [Input.Default, "w-24"],
                    ariaLabel: paramKey,
                    value: param.Value.Value.ToString("F2"),
                    type: "number",
                    onValueChange: value =>
                    {
                        if (float.TryParse(value, out var v))
                        {
                            UpdateVoiceEffectParam(index, paramKey, v);
                        }

                        return Task.CompletedTask;
                    });
            });
        }
    }

    private void UpdateSynthInfo()
    {
        if (_moogSynthIds.Value.Count > 0)
        {
            var synth = AudioGenerator.GetSource<MoogSynthSource>(_moogSynthIds.Value[0]);

            if (synth != null)
            {
                _currentPatch.Value = synth.Synth.Patch.Name;
                _currentPattern.Value = synth.Sequencer.Pattern.Name;
            }
        }
        else
        {
            _currentPatch.Value = "None";
            _currentPattern.Value = "None";
        }
    }

    private void CycleSynthPatch()
    {
        if (_moogSynthIds.Value.Count == 0)
        {
            return;
        }

        _patchIndex = (_patchIndex + 1) % Patches.Length;
        var patch = Patches[_patchIndex];

        foreach (var (_, synth) in AudioGenerator.GetSourcesOfType<MoogSynthSource>())
        {
            synth.SetPatch(patch);
        }

        UpdateSynthInfo();
    }

    private void CycleSynthPattern()
    {
        foreach (var (_, synth) in AudioGenerator.GetSourcesOfType<MoogSynthSource>())
        {
            synth.NextPattern();
        }

        UpdateSynthInfo();
    }

    private void SetSynthMode(SequencerMode mode)
    {
        foreach (var (_, synth) in AudioGenerator.GetSourcesOfType<MoogSynthSource>())
        {
            synth.SetSequencerMode(mode);
        }
    }

    private void AddEffect(string effectType)
    {
        var defaultParams = GetDefaultParams(effectType);
        var reactiveParams = EffectEntry.ToReactiveParams(defaultParams);
        var effect = CreateEffect(effectType, defaultParams);
        var entry = new EffectEntry(effectType, effect, reactiveParams);
        _activeEffects.Add(entry);
        AudioGenerator.AddEffect(effect);
    }

    private void RemoveEffect(int index)
    {
        if (index < 0 || index >= _activeEffects.Value.Count)
        {
            return;
        }

        _activeEffects.RemoveAt(index);
        AudioGenerator.RemoveEffectAt(index);
    }

    private void UpdateEffectParam(int index, string paramKey, float value)
    {
        if (index < 0 || index >= _activeEffects.Value.Count)
        {
            return;
        }

        var entry = _activeEffects.Value[index];
        entry.Params[paramKey].Value = value;
        var newEffect = CreateEffect(entry.EffectType, entry.GetParamValues());
        entry.Effect = newEffect;
        AudioGenerator.ReplaceEffect(index, newEffect);
    }

    private void ClearAllEffects()
    {
        _activeEffects.Clear();
        AudioGenerator.ClearEffects();
    }

    private void AddVoiceEffect(string effectType)
    {
        var defaultParams = GetDefaultParams(effectType);
        var reactiveParams = EffectEntry.ToReactiveParams(defaultParams);
        var effect = CreateEffect(effectType, defaultParams);
        var entry = new EffectEntry(effectType, effect, reactiveParams);
        _voiceEffects.Add(entry);
    }

    private void RemoveVoiceEffect(int index)
    {
        if (index < 0 || index >= _voiceEffects.Value.Count)
        {
            return;
        }

        _voiceEffects.RemoveAt(index);
    }

    private void UpdateVoiceEffectParam(int index, string paramKey, float value)
    {
        if (index < 0 || index >= _voiceEffects.Value.Count)
        {
            return;
        }

        var entry = _voiceEffects.Value[index];
        entry.Params[paramKey].Value = value;
        var newEffect = CreateEffect(entry.EffectType, entry.GetParamValues());
        entry.Effect = newEffect;
    }

    private void ClearVoiceEffects()
    {
        _voiceEffects.Clear();
    }

    private static Dictionary<string, float> GetDefaultParams(string effectType)
    {
        return effectType switch
        {
            "Delay" => new Dictionary<string, float>
            {
                ["delayMs"] = 320f,
                ["feedback"] = 0.35f,
                ["mix"] = 0.4f,
                ["damping"] = 0.35f
            },
            "Reverb" => new Dictionary<string, float>
            {
                ["roomSize"] = 0.5f,
                ["decay"] = 0.5f,
                ["damping"] = 0.3f,
                ["mix"] = 0.6f
            },
            "Chorus" => new Dictionary<string, float>
            {
                ["baseDelayMs"] = 18f,
                ["depthMs"] = 6f,
                ["rateHz"] = 0.8f,
                ["mix"] = 0.35f
            },
            "Tremolo" => new Dictionary<string, float>
            {
                ["rateHz"] = 5f,
                ["depth"] = 0.65f,
                ["mix"] = 0.8f
            },
            "BitCrusher" => new Dictionary<string, float>
            {
                ["bitDepth"] = 12f,
                ["downsample"] = 4f,
                ["mix"] = 0.5f
            },
            "Saturation" => new Dictionary<string, float>
            {
                ["drive"] = 2.5f,
                ["mix"] = 0.65f
            },
            "RobotVoice" => new Dictionary<string, float>
            {
                ["carrierHz"] = 110f,
                ["mix"] = 0.85f,
                ["drive"] = 0.25f
            },
            "Telephone" => new Dictionary<string, float>
            {
                ["lowCutHz"] = 300f,
                ["highCutHz"] = 3400f,
                ["mix"] = 1f,
                ["drive"] = 0.15f
            },
            _ => new Dictionary<string, float>()
        };
    }

    private static IAudioEffect CreateEffect(string effectType, Dictionary<string, float> p)
    {
        return effectType switch
        {
            "Delay" => new DelayAudioEffect(p["delayMs"], p["feedback"], p["mix"], p["damping"]),
            "Reverb" => ReverbAudioEffect.Room(p["roomSize"], p["decay"], p["damping"], wet: Math.Clamp(p["mix"], 0f, 1f) * 0.36f),
            "Chorus" => new ChorusAudioEffect(p["baseDelayMs"], p["depthMs"], p["rateHz"], p["mix"]),
            "Tremolo" => new TremoloAudioEffect(p["rateHz"], p["depth"], p["mix"]),
            "BitCrusher" => new BitCrusherAudioEffect((int)p["bitDepth"], (int)p["downsample"], p["mix"]),
            "Saturation" => new SaturationAudioEffect(p["drive"], p["mix"]),
            "RobotVoice" => new RobotVoiceAudioEffect(p["carrierHz"], p["mix"], p["drive"]),
            "Telephone" => new TelephoneAudioEffect(p["lowCutHz"], p["highCutHz"], p["mix"], p["drive"]),
            _ => throw new ArgumentException($"Unknown effect type: {effectType}")
        };
    }
}
