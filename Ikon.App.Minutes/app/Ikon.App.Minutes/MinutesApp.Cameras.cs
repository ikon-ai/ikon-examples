/// <summary>The cameras: each goes to everybody else in the call, and its owner sees it straight from the camera.</summary>
public partial class MinutesApp
{
    private readonly ConcurrentDictionary<int, (VideoInput Input, VideoPlayback? Playback)> _relays = new();

    /// <summary>The camera of each page that has one on.</summary>
    private readonly ReactiveDictionary<int, string> _cameras = new();

    private static string SurfaceOf(int client) => $"camera-{client}";

    private async Task OpenCameraAsync()
    {
        try
        {
            _camera.Value = await ClientFunctions.StartVideoCaptureAsync(ClientVideoCaptureSource.Camera);
        }
        catch (Exception e)
        {
            Log.Instance.Info($"The camera of client {ReactiveScope.ClientId} in call {CallTag} did not open: {e.Message}");
            throw new UserException("Your camera is blocked. Allow it in the browser and press the camera.");
        }
    }

    private async Task CloseCameraAsync()
    {
        if (_camera.Value is { } stream)
        {
            _camera.Value = null;
            await ClientFunctions.StopCaptureAsync(stream);
        }
    }

    private void ShowCameras()
    {
        Video.InputStartedAsync += async input =>
        {
            if (input.Kind == VideoSourceKind.Camera)
            {
                _relays[input.ClientSessionId] = (input, null);
                _cameras[input.ClientSessionId] = input.Id;
                ShowCamerasToAll();
            }
        };

        Video.InputEndedAsync += async input =>
        {
            if (_relays.TryGetValue(input.ClientSessionId, out var relay) && relay.Input.Id == input.Id && _relays.TryRemove(input.ClientSessionId, out _))
            {
                _cameras.Remove(input.ClientSessionId);
                OpenAgainAsync(input.ClientSessionId, _camera, () => _relays.ContainsKey(input.ClientSessionId), OpenCameraAsync).ObserveInBackground();
            }
        };
    }

    /// <summary>Gives every camera of the call the people who are in it now. A camera that is on before its owner joins goes to nobody.</summary>
    private void ShowCamerasToAll()
    {
        lock (_gate)
        {
            foreach (var (client, (input, playback)) in _relays.ToList())
            {
                int[] viewers = _present.ContainsKey(client) ? [.. _present.Keys.Where(c => c != client)] : [];

                if (playback is { IsEnded: false })
                {
                    playback.SetAudience(MediaTargets.To(viewers));
                }
                else if (viewers.Length > 0)
                {
                    _relays[client] = (input, Video.Play(MediaTargets.To(viewers), SurfaceOf(client), input));
                }
            }
        }
    }
}
