public partial class Tori
{
    private void SetupAudioInputHandlers()
    {
        Audio.AudioInputStreamBeginAsync += async args =>
        {
            var streamKey = $"{args.ClientSessionId}:{args.StreamId}";
            var clientId = args.ClientSessionId;
            var state = new AudioStreamState(args.SampleRate, args.ChannelCount, clientId);
            _audioStreamStates[streamKey] = state;

            _speakingStates[clientId] = new SpeakingState();

            if (_groupAudioMixer == null)
            {
                _groupAudioMixer = new GroupAudioMixer();
                _ = Task.Run(() => PumpGroupAudioMixerAsync(_groupAudioMixer));

                foreach (var p in _participants)
                {
                    _groupAudioMixer.AddParticipant(p.ClientSessionId);
                }
            }

            _groupAudioMixer.AddStream(streamKey, clientId);

            UpdateParticipant(clientId, p => p with { IsAudioEnabled = true });

            var participant = _participants.FirstOrDefault(p => p.ClientSessionId == clientId);

            if (participant != null)
            {
                InitializeSpeechRecognitionForParticipant(clientId, participant.Name);
            }
        };

        Audio.AudioInputFrameAsync += async args =>
        {
            var streamKey = $"{args.ClientSessionId}:{args.StreamId}";

            if (!_audioStreamStates.TryGetValue(streamKey, out var state))
            {
                return;
            }

            UpdateSpeakingState(args.ClientSessionId, args.Samples);

            _groupAudioMixer?.WriteSamples(streamKey, args.Samples, state.SampleRate, state.ChannelCount);

            if (_speechEnabled.Value && _participantSpeechStates.TryGetValue(state.ClientSessionId, out var speechState))
            {
                speechState.AudioChannel.Writer.TryWrite(args.Samples.ToArray());
            }
        };

        Audio.AudioInputStreamEndAsync += async args =>
        {
            var streamKey = $"{args.ClientSessionId}:{args.StreamId}";
            _groupAudioMixer?.RemoveStream(streamKey);

            if (_audioStreamStates.TryGetValue(streamKey, out var state))
            {
                StopSpeechRecognitionForParticipant(state.ClientSessionId);
            }

            if (_speakingStates.TryGetValue(args.ClientSessionId, out var speakingState) && speakingState.IsSpeaking)
            {
                speakingState.IsSpeaking = false;
            }

            _speakingStates.Remove(args.ClientSessionId);
            _audioStreamStates.Remove(streamKey);
            UpdateParticipant(args.ClientSessionId, p => p with { IsAudioEnabled = false });
        };
    }

    private async Task OnAudioCaptureStart(MediaCaptureEvent e)
    {
        _isAudioEnabled.Value = true;
        _activeAudioStreamId.Value = e.StreamId;

        var clientScope = ReactiveScope.TryGet<ClientScope>();

        if (clientScope != null)
        {
            UpdateParticipant(clientScope.Value.Id, p => p with { IsAudioEnabled = true });
        }
    }

    private async Task OnAudioCaptureStop(MediaCaptureEvent e)
    {
        _isAudioEnabled.Value = false;
        _activeAudioStreamId.Value = null;

        var clientScope = ReactiveScope.TryGet<ClientScope>();

        if (clientScope != null)
        {
            UpdateParticipant(clientScope.Value.Id, p => p with { IsAudioEnabled = false });
        }
    }

    private void UpdateSpeakingState(int clientSessionId, ReadOnlySpan<float> samples)
    {
        if (!_speakingStates.TryGetValue(clientSessionId, out var state))
        {
            return;
        }

        // Calculate RMS volume
        float sumSquares = 0;

        foreach (var t in samples)
        {
            sumSquares += t * t;
        }

        float rmsVolume = MathF.Sqrt(sumSquares / samples.Length);

        // Asymmetric EMA: fast attack, slow decay for smoother experience
        float alpha = rmsVolume > state.EmaVolume ? EmaAlphaUp : EmaAlphaDown;
        state.EmaVolume = (alpha * rmsVolume) + ((1 - alpha) * state.EmaVolume);
        state.LastAudioTime = DateTime.UtcNow;

        // Determine if speaking
        bool wasSpeaking = state.IsSpeaking;
        state.IsSpeaking = state.EmaVolume > SpeakingVolumeThreshold;

        // Trigger UI update if speaking status changed
        if (wasSpeaking != state.IsSpeaking)
        {
            _speakingStates.NotifyUpdate();
        }
    }

    private bool GetIsSpeaking(int clientSessionId)
    {
        if (!_speakingStates.TryGetValue(clientSessionId, out var state))
        {
            return false;
        }

        // Check if audio is recent enough
        if (DateTime.UtcNow - state.LastAudioTime > SpeakingTimeout)
        {
            return false;
        }

        return state.IsSpeaking;
    }

    // The pump is the call's only audio path — restart on failure so one bad frame can't leave
    // every participant permanently silent for the rest of the session.
    private async Task PumpGroupAudioMixerAsync(GroupAudioMixer groupAudioMixer)
    {
        while (true)
        {
            try
            {
                await foreach (var (participantId, frame) in groupAudioMixer.StreamAsync())
                {
                    await Audio.Raw.SendFrameAsync(MediaTargets.To([participantId]), frame.StreamId, frame.Samples, frame.SampleRate, frame.ChannelCount,
                        frame.IsFirst, frame.IsLast);
                }

                return;
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (Exception ex)
            {
                Log.Instance.Error($"Group audio mixer output failed, restarting: {ex}");
            }

            await Task.Delay(1000);
        }
    }
}
