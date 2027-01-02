public partial class Validation
{
    private readonly ClientReactive<string> _videoTapResult = new("Last tap: (tap the video)");

    private Task OnVideoCanvasTapAsync(VideoTapArgs tap)
    {
        _videoTapResult.Value = FormattableString.Invariant($"Last tap: x={tap.X:0.00}, y={tap.Y:0.00}");
        return Task.CompletedTask;
    }

    private void RenderVideoSection(UIView view)
    {
        view.Column([Layout.Column.Lg], content: view =>
        {
            RenderSyntheticVideoSection(view);

            // Camera Capture section
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Camera Capture");

                view.Column([Layout.Column.Md], content: view =>
                {
                    var cameraDevices = _availableDevices.Value
                        .Where(d => d.Kind == ClientMediaDeviceKind.VideoInput && !string.IsNullOrEmpty(d.DeviceId) && d.DeviceId != "default" && d.DeviceId != "communications")
                        .Select(d => new SelectOption(d.DeviceId, string.IsNullOrEmpty(d.Label) ? "Camera" : d.Label))
                        .ToArray();
                    var cameraOptions = new[] { new SelectOption("default", "Default") }.Concat(cameraDevices).ToArray();

                    view.Row([Layout.Row.Md, "flex-wrap mb-4 items-end"], content: view =>
                    {
                        view.Column(["flex-1 min-w-[200px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Camera");
                            view.Select(
                                ariaLabel: "Camera",
                                value: _selectedCameraId.Value,
                                options: cameraOptions,
                                disabled: _devicesLoading.Value,
                                onValueChange: async v => _selectedCameraId.Value = v);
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
                            ariaLabel: "Refresh cameras",
                            content: v => v.Icon([Icon.Default], name: "refresh-cw"));
                    });

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Codec");
                            view.Select(
                                ariaLabel: "Codec",
                                value: _cameraCodec.Value,
                                options:
                                [
                                    new SelectOption("h264", "H.264"),
                                    new SelectOption("vp8", "VP8"),
                                    new SelectOption("vp9", "VP9"),
                                    new SelectOption("av1", "AV1"),
                                ],
                                onValueChange: async v => _cameraCodec.Value = v);
                        });
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Resolution");
                            view.Select(
                                ariaLabel: "Resolution",
                                value: _cameraResolution.Value,
                                options:
                                [
                                    new SelectOption("480p", "480p"),
                                    new SelectOption("720p", "720p"),
                                    new SelectOption("1080p", "1080p"),
                                    new SelectOption("1440p", "1440p"),
                                ],
                                onValueChange: async v => _cameraResolution.Value = v);
                        });
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Bitrate (Mbps)");
                            view.TextField([Input.Default], ariaLabel: "Bitrate (Mbps)", value: _cameraBitrate.Value, type: "number", step: "0.5", min: "0.1",
                                onValueChange: async v => _cameraBitrate.Value = v);
                        });
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Framerate");
                            view.TextField([Input.Default], ariaLabel: "Framerate", value: _cameraFramerate.Value, type: "number", step: "1", min: "1", max: "120",
                                onValueChange: async v => _cameraFramerate.Value = v);
                        });
                    });

                    var camRes = ParseResolution(_cameraResolution.Value);

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        // Colour states the CLIENT truth (stamped on the press); the label states what
                        // the SERVER observed. In a validation harness the two agreeing is the check —
                        // elsewhere the label would be a needless round trip.
                        view.CaptureButton(
                            [Button.PrimaryMd, MicButton.States],
                            kind: MediaCaptureKind.Camera,
                            text: _isCameraCaptureActive.Value ? "Stop Camera" : "Start Camera",
                            captureMode: MediaCaptureButtonMode.Toggle,
                            videoOptions: new ClientVideoCaptureOptions
                            {
                                PreferredCodecs = [ParseCodec(_cameraCodec.Value)],
                                Framerate = ParseFramerate(_cameraFramerate.Value),
                                Width = camRes.Width,
                                Height = camRes.Height,
                                Bitrate = ParseBitrateMbps(_cameraBitrate.Value),
                                DeviceId = GetSelectedDeviceId(_selectedCameraId.Value),
                            },
                            onCaptureStart: async _ =>
                            {
                                _isCameraCaptureActive.Value = true;
                            },
                            onCaptureStop: async _ =>
                            {
                                _isCameraCaptureActive.Value = false;
                                CleanupCameraEcho();
                            });
                    });

                    if (_cameraEchoSurface.Value != null)
                    {
                        view.Text([Text.Caption, "mb-2"], $"Camera dimensions: {_cameraWidth.Value}x{_cameraHeight.Value}");
                        view.Text([Text.Caption, "mb-2"], _cameraEchoStatus.Value, props: TestId("video-camera-echo"));
                        RenderEchoControls(view);
                        view.Box([Media.VideoContainer], content: view =>
                        {
                            view.VideoSurface(
                                [Media.Fill, Media.Mirror], surface: _cameraEchoSurface.Value,
                                fit: EchoFit,
                                width: _cameraWidth.Value > 0 ? _cameraWidth.Value : 640,
                                height: _cameraHeight.Value > 0 ? _cameraHeight.Value : 480,
                                onTap: OnVideoCanvasTapAsync);
                        });
                        view.Text([Text.Caption, "mt-2 tabular-nums"], _videoTapResult.Value, props: TestId("video-tap-result"));
                    }
                    else
                    {
                        view.Box([Media.EmptyState], content: view =>
                        {
                            view.Column([Layout.Column.Center], content: view =>
                            {
                                view.Icon([Media.PlaceholderIcon], name: "video-off");
                                view.Text([Media.PlaceholderText], "No camera stream");
                                view.Text([Media.PlaceholderHint], "Click Start Camera to begin");
                            });
                        });
                    }
                });
            });

            // Screen Capture section
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Screen Capture");

                view.Column([Layout.Column.Md], content: view =>
                {
                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Codec");
                            view.Select(
                                ariaLabel: "Codec",
                                value: _screenCodec.Value,
                                options:
                                [
                                    new SelectOption("h264", "H.264"),
                                    new SelectOption("vp8", "VP8"),
                                    new SelectOption("vp9", "VP9"),
                                    new SelectOption("av1", "AV1"),
                                ],
                                onValueChange: async v => _screenCodec.Value = v);
                        });
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Bitrate (Mbps)");
                            view.TextField([Input.Default], ariaLabel: "Bitrate (Mbps)", value: _screenBitrate.Value, type: "number", step: "0.5", min: "0.1",
                                onValueChange: async v => _screenBitrate.Value = v);
                        });
                        view.Column(["flex-1 min-w-[120px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Framerate");
                            view.TextField([Input.Default], ariaLabel: "Framerate", value: _screenFramerate.Value, type: "number", step: "1", min: "1", max: "120",
                                onValueChange: async v => _screenFramerate.Value = v);
                        });
                    });

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        // Colour states the CLIENT truth (stamped on the press); the label states what
                        // the SERVER observed. In a validation harness the two agreeing is the check —
                        // elsewhere the label would be a needless round trip.
                        view.CaptureButton(
                            [Button.PrimaryMd, MicButton.States],
                            kind: MediaCaptureKind.Screen,
                            text: _isScreenCaptureActive.Value ? "Stop Screen" : "Start Screen",
                            captureMode: MediaCaptureButtonMode.Toggle,
                            videoOptions: new ClientVideoCaptureOptions
                            {
                                PreferredCodecs = [ParseCodec(_screenCodec.Value)],
                                Framerate = ParseFramerate(_screenFramerate.Value),
                                Bitrate = ParseBitrateMbps(_screenBitrate.Value),
                            },
                            onCaptureStart: async _ =>
                            {
                                _isScreenCaptureActive.Value = true;
                            },
                            onCaptureStop: async _ =>
                            {
                                _isScreenCaptureActive.Value = false;
                                CleanupScreenEcho();
                            });
                    });

                    if (_screenEchoSurface.Value != null)
                    {
                        view.Text([Text.Caption, "mb-2"], $"Screen dimensions: {_screenWidth.Value}x{_screenHeight.Value}");
                        view.Text([Text.Caption, "mb-2"], _screenEchoStatus.Value, props: TestId("video-screen-echo"));
                        view.Box([Media.VideoContainer], content: view =>
                        {
                            view.VideoSurface(
                                [Media.Fill], surface: _screenEchoSurface.Value,
                                width: _screenWidth.Value > 0 ? _screenWidth.Value : 640,
                                height: _screenHeight.Value > 0 ? _screenHeight.Value : 480,
                                onTap: OnVideoCanvasTapAsync);
                        });
                        view.Text([Text.Caption, "mt-2 tabular-nums"], _videoTapResult.Value);
                    }
                    else
                    {
                        view.Box([Media.EmptyState], content: view =>
                        {
                            view.Column([Layout.Column.Center], content: view =>
                            {
                                view.Icon([Media.PlaceholderIcon], name: "monitor");
                                view.Text([Media.PlaceholderText], "No screen stream");
                                view.Text([Media.PlaceholderHint], "Click Start Screen to begin");
                            });
                        });
                    }
                });
            });

            // Image Capture section
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Image Capture");

                view.Column([Layout.Column.Md], content: view =>
                {
                    var imageCameraDevices = _availableDevices.Value
                        .Where(d => d.Kind == ClientMediaDeviceKind.VideoInput && !string.IsNullOrEmpty(d.DeviceId) && d.DeviceId != "default" && d.DeviceId != "communications")
                        .Select(d => new SelectOption(d.DeviceId, string.IsNullOrEmpty(d.Label) ? "Camera" : d.Label))
                        .ToArray();
                    var imageCameraOptions = new[] { new SelectOption("default", "Default") }.Concat(imageCameraDevices).ToArray();

                    view.Row([Layout.Row.Md, "flex-wrap mb-4 items-end"], content: view =>
                    {
                        view.Column(["flex-1 min-w-[200px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Camera");
                            view.Select(
                                ariaLabel: "Camera",
                                value: _selectedImageCameraId.Value,
                                options: imageCameraOptions,
                                disabled: _devicesLoading.Value,
                                onValueChange: async v => _selectedImageCameraId.Value = v);
                        });
                        view.Column(["flex-1 min-w-[140px]"], content: view =>
                        {
                            view.Text([Text.Caption, "mb-1"], "Facing");
                            view.Select(
                                ariaLabel: "Facing",
                                value: _selectedImageFacing.Value,
                                options:
                                [
                                    new SelectOption("auto", "Auto"),
                                    new SelectOption("user", "Front"),
                                    new SelectOption("environment", "Back"),
                                ],
                                onValueChange: async v => _selectedImageFacing.Value = v);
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
                            ariaLabel: "Refresh cameras",
                            content: v => v.Icon([Icon.Default], name: "refresh-cw"));
                    });

                    var imageDeviceId = GetSelectedDeviceId(_selectedImageCameraId.Value);
                    var imageFacing = _selectedImageFacing.Value switch
                    {
                        "user" => (CameraFacing?)CameraFacing.User,
                        "environment" => CameraFacing.Environment,
                        _ => null
                    };
                    var imageConstraints = (imageDeviceId != null || imageFacing != null)
                        ? new CaptureImageConstraints { DeviceId = imageDeviceId, FacingMode = imageFacing }
                        : null;

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        Func<ImageCaptureActionEvent, Task> handleCaptured = async img =>
                        {
                            if (img.Success && img.Data != null)
                            {
                                _capturedImageData.Value = img.Data;
                                _capturedImageMime.Value = img.Mime;
                                _capturedImageWidth.Value = img.Width;
                                _capturedImageHeight.Value = img.Height;
                                RecordClientImage(Convert.FromBase64String(img.Data));
                            }
                        };

                        view.ActionButton([Button.PrimaryMd],
                            action: ActionKind.CaptureImage,
                            text: "Capture Image",
                            options: new CaptureImageActionOptions
                            {
                                Mode = CaptureImageMode.Headless,
                                Width = 1920,
                                Height = 1080,
                                Format = ClientImageCaptureFormat.Jpeg,
                                Quality = 0.9,
                                Constraints = imageConstraints
                            },
                            onActionComplete: async result =>
                            {
                                if (result is ImageCaptureActionEvent img)
                                {
                                    await handleCaptured(img);
                                }
                            });

                        view.ActionButton([Button.PrimaryMd],
                            action: ActionKind.CaptureImage,
                            text: "Capture Image (Native)",
                            options: new CaptureImageActionOptions
                            {
                                Mode = CaptureImageMode.Native,
                                Width = 1920,
                                Height = 1080,
                                Format = ClientImageCaptureFormat.Jpeg,
                                Quality = 0.9,
                                Constraints = imageConstraints
                            },
                            onActionComplete: async result =>
                            {
                                if (result is ImageCaptureActionEvent img)
                                {
                                    await handleCaptured(img);
                                }
                            });

                        if (_capturedImageData.Value != null)
                        {
                            view.Button(
                                [Button.ErrorMd],
                                text: "Clear Image",
                                onClick: async () =>
                                {
                                    _capturedImageData.Value = null;
                                    _capturedImageMime.Value = null;
                                    _capturedImageWidth.Value = 0;
                                    _capturedImageHeight.Value = 0;
                                });
                        }
                    });

                    if (_capturedImageData.Value != null && _capturedImageMime.Value != null)
                    {
                        var dataUrl = $"data:{_capturedImageMime.Value};base64,{_capturedImageData.Value}";
                        view.Text([Text.Caption, "mb-2"], $"Captured: {_capturedImageWidth.Value}x{_capturedImageHeight.Value}");
                        view.Box([Media.VideoContainer], content: view =>
                        {
                            view.Image([Media.Fill], src: dataUrl, alt: "Captured image");
                        });
                    }
                    else
                    {
                        view.Box([Media.EmptyState], content: view =>
                        {
                            view.Column([Layout.Column.Center], content: view =>
                            {
                                view.Icon([Media.PlaceholderIcon], name: "camera");
                                view.Text([Media.PlaceholderText], "No image captured");
                                view.Text([Media.PlaceholderHint], "Click Capture Image to take a photo");
                            });
                        });
                    }
                });
            });

            // Video URL Player section
            view.Box([Card.Default, "p-6"], content: view =>
            {
                view.Text([Text.H2, "mb-4"], "Video URL Player");

                view.Column([Layout.Column.Md], content: view =>
                {
                    view.TextField(
                        [Input.Default, "mb-4"],
                        defaultValue: _videoUrl.Value,
                        placeholder: "Enter video URL",
                        onValueChange: value =>
                        {
                            _videoUrl.Value = value;
                            return Task.CompletedTask;
                        });

                    view.Row([Layout.Row.Md, "flex-wrap mb-4"], content: view =>
                    {
                        view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                        {
                            view.Switch(
                                [Switch.Default],
                                value: _videoUrlLoop.Value,
                                onValueChange: value =>
                                {
                                    _videoUrlLoop.Value = value;
                                    return Task.CompletedTask;
                                },
                                content: view => view.SwitchThumb([Switch.Thumb]),
                                label: "Loop");
                        });

                        view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                        {
                            view.Switch(
                                [Switch.Default],
                                value: _videoUrlMuted.Value,
                                onValueChange: value =>
                                {
                                    _videoUrlMuted.Value = value;
                                    return Task.CompletedTask;
                                },
                                content: view => view.SwitchThumb([Switch.Thumb]),
                                label: "Muted");
                        });

                        view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                        {
                            view.Switch(
                                [Switch.Default],
                                value: _videoUrlControls.Value,
                                onValueChange: value =>
                                {
                                    _videoUrlControls.Value = value;
                                    return Task.CompletedTask;
                                },
                                content: view => view.SwitchThumb([Switch.Thumb]),
                                label: "Controls");
                        });
                    });

                    if (!string.IsNullOrEmpty(_videoUrl.Value))
                    {
                        view.Box([Media.VideoContainer], props: TestId("video-url-player"), content: view =>
                        {
                            view.VideoUrlPlayer(
                                ["w-full h-full"],
                                url: _videoUrl.Value,
                                controls: _videoUrlControls.Value,
                                loop: _videoUrlLoop.Value,
                                muted: _videoUrlMuted.Value,
                                playsInline: true);
                        });
                    }
                });
            });

            RenderMediaCountersSection(view);
        });
    }
}
