public partial class Validation
{
    // An upload's bytes or path travel with its name and mime type as one reference, so a run never
    // pairs one upload's file with another's type; the lock keeps the shown file name on the same upload.
    private sealed record UploadedInput(byte[] Data, string MimeType);

    private sealed record UploadedFile(string Path, string Name, string MimeType);

    // Each validation run signs in a new test user, so without an expiry every run would leave its results behind
    private static readonly TimeSpan DownloadLinkLifetime = TimeSpan.FromDays(1);

    private readonly Lock _uploadedInputLock = new();

    // Access gate for the password-protected sections (Ikon.AI, Payments, Database, …). One unlock
    // covers them all for the person who entered the password, and only them: shared across the
    // instance, one unlock opened every gated tab to every later visitor, and what one visitor typed
    // showed in everyone's password field.
    private readonly UserReactive<string> _sectionPassword = new("");
    private readonly UserReactive<bool> _sectionUnlocked = new(false);
    private readonly UserReactive<bool> _sectionPasswordError = new(false);

    // Chat model/region selection
    private readonly ClientReactive<string> _chatModel = new(nameof(LLMModel.Claude55Sonnet));
    private readonly ClientReactive<string> _chatRegion = new(nameof(ModelRegion.Global));

    // Classifier state
    private readonly ClientReactive<string> _classifierModel = new(nameof(ClassificationModel.OpenAIOmniModeration));
    private readonly ClientReactive<string> _classifierInput = new("Hello world!");
    private readonly Reactive<bool> _classifierProcessing = new(false);
    private readonly Reactive<string?> _classifierResult = new(null);
    private readonly Reactive<string?> _classifierError = new(null);
    private readonly Reactive<string?> _classifierStatus = new(null);

    // EmbeddingGenerator state
    private readonly ClientReactive<string> _embeddingModel = new(nameof(EmbeddingModel.OpenAI3Small));
    private readonly ClientReactive<string> _embeddingInput = new("Example sentence for embedding");
    private readonly ClientReactive<string> _embeddingType = new(nameof(EmbeddingType.Document));
    private readonly Reactive<bool> _embeddingProcessing = new(false);
    private readonly Reactive<string?> _embeddingResult = new(null);
    private readonly Reactive<string?> _embeddingError = new(null);
    private readonly Reactive<string?> _embeddingStatus = new(null);
    private readonly ClientReactive<bool> _embeddingAllowTruncation = new(false);

    // WebSearcher state
    private readonly ClientReactive<string> _webSearcherModel = new(nameof(WebSearcherModel.Google));
    private readonly ClientReactive<string> _webSearcherQuery = new("Finnish ice hockey teams");
    private readonly Reactive<int> _webSearcherMaxResults = new(5);
    private readonly Reactive<bool> _webSearcherProcessing = new(false);
    private readonly Reactive<string?> _webSearcherResult = new(null);
    private readonly Reactive<string?> _webSearcherError = new(null);
    private readonly Reactive<string?> _webSearcherStatus = new(null);

    // WebScraper state
    private readonly ClientReactive<string> _webScraperModel = new(nameof(WebScraperModel.Jina));
    private readonly ClientReactive<string> _webScraperUrl = new("https://example.com");
    private readonly ClientReactive<string> _webScraperOutputFormat = new(nameof(WebScraperOutputFormat.Markdown));
    private readonly Reactive<bool> _webScraperProcessing = new(false);
    private readonly Reactive<string?> _webScraperResult = new(null);
    private readonly Reactive<string?> _webScraperError = new(null);
    private readonly Reactive<string?> _webScraperStatus = new(null);

    // Reranker state
    private readonly ClientReactive<string> _rerankerModel = new(nameof(RerankModel.CohereRerank4Fast));
    private readonly ClientReactive<string> _rerankerQuery = new("What is the latest in artificial intelligence?");
    private readonly ClientReactive<string> _rerankerDocuments = new("Document about AI\nDocument about cooking\nDocument about space exploration");
    private readonly Reactive<bool> _rerankerProcessing = new(false);
    private readonly Reactive<string?> _rerankerResult = new(null);
    private readonly Reactive<string?> _rerankerError = new(null);
    private readonly Reactive<string?> _rerankerStatus = new(null);
    private readonly ClientReactive<bool> _rerankerAllowTruncation = new(false);

    // ImageGenerator state
    private readonly ClientReactive<string> _imageGeneratorModel = new(nameof(ImageGeneratorModel.Gemini31FlashLiteImage));
    private readonly ClientReactive<string> _imageGeneratorPrompt = new("A serene mountain landscape at sunset");
    private readonly ClientReactive<string> _imageGeneratorNegativePrompt = new("");
    private readonly Reactive<int> _imageGeneratorWidth = new(1024);
    private readonly Reactive<int> _imageGeneratorHeight = new(1024);
    private readonly Reactive<int> _imageGeneratorSeed = new(0);
    private readonly Reactive<bool> _imageGeneratorProcessing = new(false);
    private readonly Reactive<string?> _imageGeneratorResult = new(null);
    private readonly Reactive<string?> _imageGeneratorError = new(null);
    private readonly Reactive<string?> _imageGeneratorStatus = new(null);
    private readonly Reactive<string?> _imageGeneratorDownloadUrl = new(null);
    private readonly Reactive<string?> _imageGeneratorProvenance = new(null);
    private readonly Reactive<int> _imageGeneratorSteps = new(0);
    private readonly ClientReactive<string> _imageGeneratorQuality = new(nameof(ImageQuality.Auto));
    private readonly ClientReactive<string> _imageGeneratorBackground = new(nameof(ImageBackground.Auto));
    private readonly ClientReactive<bool> _imageGeneratorUpsamplePrompt = new(false);
    private readonly Reactive<int> _imageGeneratorCount = new(1);
    private UploadedInput? _imageGeneratorInputImage;
    private readonly Reactive<string> _imageGeneratorInputImageName = new("");
    private readonly ReactiveList<string> _imageGeneratorResultDataUrls = new();

    // SpeechGenerator state
    private readonly Reactive<string> _speechGeneratorModel = new(nameof(SpeechGeneratorModel.Gemini38FlashTts));
    private readonly ClientReactive<string> _speechGeneratorText = new("Hello, this is a test of the speech generation system.");
    // Kore is Gemini38FlashTts's own default voice; choosing a model loads that model's voice list
    private readonly Reactive<string> _speechGeneratorVoiceId = new("Kore");
    private readonly Reactive<IReadOnlyList<string>> _speechGeneratorVoiceIds = new(["Kore"]);
    // Empty so the card's automated run sends no language. ElevenLabs is the model to select when the
    // field itself is what is being exercised.
    private readonly ClientReactive<string> _speechGeneratorLanguage = new("");
    private readonly ClientReactive<string> _speechGeneratorInstructions = new("");
    private readonly Reactive<bool> _speechGeneratorProcessing = new(false);
    private readonly Reactive<string?> _speechGeneratorResult = new(null);
    private readonly Reactive<string?> _speechGeneratorError = new(null);
    private readonly Reactive<string?> _speechGeneratorStatus = new(null);
    private SpeechGenerator? _speechGenerator;
    private readonly Reactive<string?> _speechGeneratorDownloadUrl = new(null);

    // SpeechRecognizer state
    private readonly Reactive<string> _speechRecognizerModel = new(nameof(SpeechRecognizerModel.GptTranscribe));
    private readonly Reactive<string> _speechRecognizerLanguage = new("en-US");
    private readonly Reactive<bool> _speechRecognizerRecording = new(false);
    private readonly Reactive<bool> _speechRecognizerProcessing = new(false);
    private readonly Reactive<string?> _speechRecognizerResult = new(null);
    private readonly Reactive<string?> _speechRecognizerError = new(null);
    private readonly Reactive<string?> _speechRecognizerStatus = new(null);
    private SpeechRecognizer? _speechRecognizerInstance;
    private readonly Reactive<bool> _speechRecognizerContinuous = new(false);
    private Channel<float[]>? _speechRecognizerChannel;
    private CancellationTokenSource? _speechRecognizerCts;
    private readonly Reactive<string?> _speechRecognizerDetail = new(null);
    private readonly Reactive<bool> _speechRecognizerDiarize = new(false);
    private readonly Reactive<int> _speechRecognizerEndOfTurnSilenceMs = new(0);
    private readonly Reactive<double> _speechRecognizerEndOfTurnConfidence = new(0);
    private readonly Reactive<string?> _speechRecognizerEvents = new(null);

    private sealed class SpeechRecognizerBuffer
    {
        public List<float> Samples { get; } = [];
        public int SampleRate;
        public int ChannelCount;
    }

    private readonly Dictionary<string, SpeechRecognizerBuffer> _speechRecognizerBuffers = new();
    private readonly Dictionary<string, (int SampleRate, int ChannelCount)> _speechRecognizerStreamInfo = new();

    // OCR state
    private readonly ClientReactive<string> _ocrModel = new(nameof(OCRModel.AzureDocumentIntelligence));
    private readonly Reactive<bool> _ocrProcessing = new(false);
    private readonly Reactive<string?> _ocrResult = new(null);
    private readonly Reactive<string?> _ocrError = new(null);
    private readonly Reactive<string?> _ocrStatus = new(null);
    private readonly Reactive<string> _ocrFileName = new("");
    private string? _ocrFilePath;
    private readonly Reactive<string?> _ocrDownloadUrl = new(null);
    private string? _ocrFullResult;

    // FileConverter state
    private readonly ClientReactive<string> _fileConverterModel = new(nameof(FileConverterModel.ConvertApi));
    private readonly Reactive<bool> _fileConverterProcessing = new(false);
    private readonly Reactive<string?> _fileConverterResult = new(null);
    private readonly Reactive<string?> _fileConverterError = new(null);
    private readonly Reactive<string?> _fileConverterStatus = new(null);
    private readonly Reactive<string> _fileConverterFileName = new("");
    private UploadedFile? _fileConverterFile;
    private readonly Reactive<string?> _fileConverterDownloadUrl = new(null);

    // VideoGenerator state. The defaults give the cheapest and fastest generation, because the scheduled
    // validation presses Generate without changing them. A one-second 480p Grok Imagine Lite clip costs
    // about $0.03 and takes about 20 seconds, while most models take minutes for a five-second clip
    private readonly ClientReactive<string> _videoGeneratorModel = new(nameof(VideoGeneratorModel.GrokImagineVideo15Lite));
    private readonly ClientReactive<string> _videoGeneratorPrompt = new("A cat playing with a ball of yarn");
    private readonly Reactive<int> _videoGeneratorLength = new(1);
    private readonly ClientReactive<string> _videoGeneratorResolution = new(nameof(VideoGeneratorResolution.Resolution480p));
    private readonly ClientReactive<string> _videoGeneratorAspectRatio = new(nameof(VideoGeneratorAspectRatio.Ratio16x9));
    private readonly Reactive<bool> _videoGeneratorProcessing = new(false);
    private readonly Reactive<string?> _videoGeneratorResultUrl = new(null);
    private readonly Reactive<string?> _videoGeneratorError = new(null);
    private readonly Reactive<string?> _videoGeneratorStatus = new(null);
    private readonly ClientReactive<string> _videoGeneratorNegativePrompt = new("");
    private readonly Reactive<int> _videoGeneratorSeed = new(0);
    private readonly ClientReactive<bool> _videoGeneratorGenerateAudio = new(false);
    private UploadedInput? _videoGeneratorInputImage;
    private readonly Reactive<string> _videoGeneratorInputImageName = new("");

    // SoundEffectGenerator state
    private readonly ClientReactive<string> _soundEffectModel = new(nameof(SoundEffectGeneratorModel.ElevenLabsV3));
    private readonly ClientReactive<string> _soundEffectPrompt = new("Thunder rumbling in the distance");
    private readonly Reactive<double> _soundEffectDuration = new(5.0);
    private readonly Reactive<bool> _soundEffectProcessing = new(false);
    private readonly Reactive<string?> _soundEffectResult = new(null);
    private readonly Reactive<string?> _soundEffectError = new(null);
    private readonly Reactive<string?> _soundEffectStatus = new(null);
    private readonly Reactive<string?> _soundEffectDownloadUrl = new(null);
    private readonly ClientReactive<double> _soundEffectPromptInfluence = new(0.3);
    private readonly ClientReactive<bool> _soundEffectLoop = new(false);
    private readonly ClientReactive<bool> _soundEffectBuffered = new(false);

    // MusicGenerator state
    private readonly ClientReactive<string> _musicModel = new(nameof(MusicGeneratorModel.ElevenLabsMusicV2));
    private readonly ClientReactive<string> _musicPrompt = new("An upbeat orchestral victory fanfare, bright and triumphant");
    private readonly Reactive<double> _musicDuration = new(10.0);
    private readonly Reactive<double> _musicStrength = new(0.9);
    private readonly Reactive<bool> _musicProcessing = new(false);
    private readonly Reactive<string?> _musicResult = new(null);
    private readonly Reactive<string?> _musicError = new(null);
    private readonly Reactive<string?> _musicStatus = new(null);
    private readonly Reactive<string?> _musicDownloadUrl = new(null);
    private UploadedInput? _musicInputAudio;
    private readonly Reactive<string> _musicInputAudioName = new("");

    // VideoEnhancer state
    private readonly ClientReactive<string> _videoEnhancerModel = new("TensorPixFpsBoost");
    private readonly ClientReactive<string> _videoEnhancerVideoUrl = new("");
    private readonly Reactive<bool> _videoEnhancerProcessing = new(false);
    private readonly Reactive<string?> _videoEnhancerResultUrl = new(null);
    private readonly Reactive<string?> _videoEnhancerError = new(null);
    private readonly Reactive<string?> _videoEnhancerStatus = new(null);
    private readonly Reactive<int> _videoEnhancerTargetFps = new(0);
    private readonly Reactive<int> _videoEnhancerStartFrame = new(0);
    private readonly Reactive<int> _videoEnhancerEndFrame = new(0);
    private readonly Reactive<string?> _videoEnhancerResultInfo = new(null);

    // ImageSegmenter state
    private readonly ClientReactive<string> _imageSegmenterModel = new(nameof(ImageSegmenterModel.Sam31));
    private readonly ClientReactive<string> _imageSegmenterPrompt = new("person");
    private readonly Reactive<bool> _imageSegmenterProcessing = new(false);
    private readonly Reactive<string?> _imageSegmenterResult = new(null);
    private readonly Reactive<string?> _imageSegmenterError = new(null);
    private readonly Reactive<string?> _imageSegmenterStatus = new(null);
    private readonly Reactive<string> _imageSegmenterFileName = new("");
    private UploadedFile? _imageSegmenterFile;
    private readonly ReactiveList<string> _imageSegmenterImageDataUrls = new();

    // ImageUpscaler state
    private readonly ClientReactive<string> _imageUpscalerModel = new(nameof(ImageUpscalerModel.SeedVr2));
    private readonly Reactive<int> _imageUpscalerScaleFactor = new(2);
    private readonly Reactive<double> _imageUpscalerCreativity = new(0);
    private readonly Reactive<bool> _imageUpscalerProcessing = new(false);
    private readonly Reactive<string?> _imageUpscalerResult = new(null);
    private readonly Reactive<string?> _imageUpscalerError = new(null);
    private readonly Reactive<string?> _imageUpscalerStatus = new(null);
    private readonly Reactive<string> _imageUpscalerFileName = new("");
    private UploadedFile? _imageUpscalerFile;
    private readonly Reactive<string?> _imageUpscalerImageDataUrl = new(null);

    // DepthEstimator state
    private readonly ClientReactive<string> _depthEstimatorModel = new(nameof(DepthEstimatorModel.DepthAnythingV2));
    private readonly Reactive<bool> _depthEstimatorProcessing = new(false);
    private readonly Reactive<string?> _depthEstimatorResult = new(null);
    private readonly Reactive<string?> _depthEstimatorError = new(null);
    private readonly Reactive<string?> _depthEstimatorStatus = new(null);
    private readonly Reactive<string> _depthEstimatorFileName = new("");
    private UploadedFile? _depthEstimatorFile;
    private readonly Reactive<string?> _depthEstimatorImageDataUrl = new(null);

    // MeshGenerator state
    private readonly ClientReactive<string> _meshGeneratorModel = new(nameof(MeshGeneratorModel.Meshy75));
    private readonly ClientReactive<string> _meshGeneratorPrompt = new("A low-poly treasure chest");
    private readonly ClientReactive<bool> _meshGeneratorTexture = new(true);
    private readonly Reactive<bool> _meshGeneratorProcessing = new(false);
    private readonly Reactive<string?> _meshGeneratorResult = new(null);
    private readonly Reactive<string?> _meshGeneratorError = new(null);
    private readonly Reactive<string?> _meshGeneratorStatus = new(null);
    private UploadedInput? _meshGeneratorInputImage;
    private readonly Reactive<string> _meshGeneratorInputImageName = new("");
    private MeshGeneratorResult? _meshGeneratorResultData;
    private IReadOnlyList<(string Label, string Url)> _meshGeneratorLinks = [];
    private string? _meshThumbnailLink;

    private static List<SelectOption> GetModelOptions<T>() where T : struct, Enum
        => Enum.GetValues<T>().Select(v => new SelectOption(v.ToString(), v.ToString())).ToList();

    private static Dictionary<string, object> TestId(string id) => new() { ["data-testid"] = id };

    // A Checkbox, Switch or Slider names itself from nothing; a caption rendered beside it in a
    // Row associates nothing, so the name goes on the control
    private static Dictionary<string, object> AriaLabel(string label, string? testId = null)
    {
        var props = new Dictionary<string, object> { ["aria-label"] = label };

        if (testId != null)
        {
            props["data-testid"] = testId;
        }

        return props;
    }

    private static List<SelectOption> GetSpeechRecognizerModelOptions(bool continuousMode)
    {
        return AIModelEnum.Current<SpeechRecognizerModel>()
            .Where(m => continuousMode || SpeechRecognizer.GetCapabilities(m).SupportsBatchRecognition)
            .Select(v => new SelectOption(v.ToString(), v.ToString()))
            .ToList();
    }

    private async Task<string?> UploadForDownloadAsync(string filename, byte[] data, string mimeType)
    {
        var uri = new AssetUri(AssetClass.CloudFilePublic, $"validation/{filename}",
            spaceId: app.GlobalState.SpaceId,
            userId: app.SessionIdentity.UserId);
        await Asset.Instance.SetBytesAsync(uri, data, new AssetMetadata(mimeType: mimeType, expiresAt: DateTime.UtcNow.Add(DownloadLinkLifetime)));
        var metadata = await Asset.Instance.GetMetadataAsync(uri);
        return metadata.Url;
    }

    // The password is compiled in from IKON_VALIDATION_APP_PASSWORD, which CI sets and a laptop
    // usually does not. A build without it stays locked wherever others can open the app: opening the gate there turned a
    // hand-made deploy into a public one, which is how production came to show Payments to anyone.
    private static bool PasswordConfigured => !string.IsNullOrEmpty(BuildConstants.ValidationAppPassword);

    private bool SectionsUnlocked() =>
        IsDeveloperRun || (PasswordConfigured && _sectionUnlocked.Value);

    // Gates a section behind the validation app password. Returns true when the lock screen was
    // rendered — the caller should then return without drawing the real content. A single unlock
    // covers every gated section. A developer's own run is never gated.
    private bool RenderSectionLocked(UIView view, string title)
    {
        if (SectionsUnlocked())
        {
            return false;
        }

        if (!PasswordConfigured)
        {
            view.Box([Card.Default, "p-6 mb-6"], content: view =>
            {
                view.Text([Text.H2, "mb-2"], title);
                view.Text([Text.Body], "Locked: this build has no password. Set IKON_VALIDATION_APP_PASSWORD when you build the app or make its release.");
            });

            return true;
        }

        view.Column([Layout.Column.Lg], content: view =>
        {
            view.Box([Card.Default, "p-6 mb-6"], content: view =>
            {
                view.Text([Text.H2, "mb-2"], title);
                view.Text([Text.Caption, "mb-4"], $"Enter password to access the {title} section.");

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Password");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "Password",
                        value: _sectionPassword.Value,
                        type: "password",
                        onValueChange: async v =>
                        {
                            _sectionPassword.Value = v ?? "";
                            _sectionPasswordError.Value = false;
                        },
                        onSubmit: async submitted =>
                        {
                            if (submitted == BuildConstants.ValidationAppPassword)
                            {
                                _sectionUnlocked.Value = true;
                                _sectionPasswordError.Value = false;
                            }
                            else
                            {
                                _sectionPasswordError.Value = true;
                            }
                        });
                });

                view.Button(
                    [Button.PrimaryMd, "mt-4"],
                    text: "Unlock",
                    disabled: string.IsNullOrEmpty(_sectionPassword.Value),
                    disabledReason: "Type the password first",
                    onClick: async () =>
                    {
                        if (_sectionPassword.Value == BuildConstants.ValidationAppPassword)
                        {
                            _sectionUnlocked.Value = true;
                            _sectionPasswordError.Value = false;
                        }
                        else
                        {
                            _sectionPasswordError.Value = true;
                        }
                    });

                if (_sectionPasswordError.Value)
                {
                    view.Box([Alert.Error, "mt-4"], content: view =>
                    {
                        view.Text([Alert.Description], "Incorrect password");
                    });
                }
            });
        });

        return true;
    }

    private void RenderIkonAISection(UIView view)
    {
        if (RenderSectionLocked(view, "Ikon.AI Library"))
        {
            return;
        }

        view.Column([Layout.Column.Lg], content: view =>
        {
            view.Text([Text.H2], "Ikon.AI Library");

            RenderChatCard(view);
            RenderAIProvidersCard(view);
            RenderClassifierCard(view);
            RenderDeciderCard(view);
            RenderDepthEstimatorCard(view);
            RenderEmbeddingGeneratorCard(view);
            RenderFileConverterCard(view);
            RenderImageGeneratorCard(view);
            RenderImageSegmenterCard(view);
            RenderImageUpscalerCard(view);
            RenderMeshGeneratorCard(view);
            RenderMeshAnimationLibraryCard(view);
            RenderMusicGeneratorCard(view);
            RenderOCRCard(view);
            RenderRerankerCard(view);
            RenderSoundEffectGeneratorCard(view);
            RenderSpeechGeneratorCard(view);
            RenderSpeechRecognizerCard(view);
            RenderVideoEnhancerCard(view);
            RenderVideoGeneratorCard(view);
            RenderVideoSegmenterCard(view);
            RenderVideoUnderstandingCard(view);
            RenderWebScraperCard(view);
            RenderWebSearcherCard(view);
        });
    }

    private void RenderClassifierCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Classifier");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _classifierModel.Value,
                        options: GetModelOptions<ClassificationModel>(),
                        onValueChange: async v => _classifierModel.Value = v ?? _classifierModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Text to Classify");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Text to Classify",
                        value: _classifierInput.Value,
                        onValueChange: async v => _classifierInput.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Classify",
                        props: TestId("ai-classifier-run"),
                        disabled: _classifierProcessing.Value || string.IsNullOrWhiteSpace(_classifierInput.Value),
                        onClick: ClassifyTextAsync);

                    if (_classifierProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_classifierError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-classifier-error"), content: view =>
                    {
                        view.Text([Alert.Description], _classifierError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_classifierResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-classifier-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Result");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _classifierResult.Value);
                    });
                }

                RenderAIStatus(view, _classifierStatus, "ai-classifier-status");
            });
        });
    }

    private async Task ClassifyTextAsync()
    {
        using var _ = _classifierProcessing.AsToken();
        _classifierError.Value = null;
        _classifierResult.Value = null;
        _classifierStatus.Value = null;

        try
        {
            var model = Enum.Parse<ClassificationModel>(_classifierModel.Value);
            using var classifier = new Classifier(model);

            var result = await classifier.ClassifyAsync(_classifierInput.Value);

            var output = $"Flagged: {result.IsFlagged}";

            if (result.Details.Count > 0)
            {
                output += "\n\nDetails:";

                foreach (var detail in result.Details.Where(d => d.IsFlagged || d.Score > 0.01))
                {
                    output += $"\n  {detail.Label}: {detail.Score:F4} (Flagged: {detail.IsFlagged})";
                }
            }

            _classifierResult.Value = output;
            _classifierStatus.Value = CheckClassification(result);
        }
        catch (Exception ex)
        {
            _classifierError.Value = ex.Message;
            _classifierStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderEmbeddingGeneratorCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Embedding Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _embeddingModel.Value,
                        options: GetModelOptions<EmbeddingModel>(),
                        onValueChange: async v => _embeddingModel.Value = v ?? _embeddingModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Embedding Type");
                    view.Select(
                        ariaLabel: "Embedding Type",
                        value: _embeddingType.Value,
                        options: GetModelOptions<EmbeddingType>(),
                        onValueChange: async v => _embeddingType.Value = v ?? _embeddingType.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Text");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Text",
                        value: _embeddingInput.Value,
                        onValueChange: async v => _embeddingInput.Value = v ?? "");
                });

                view.Checkbox([Checkbox.Default],
                    label: "Allow truncation (Cohere, Voyage, Jina, Vertex cut an over-long input instead of refusing it)",
                    value: _embeddingAllowTruncation.Value,
                    onValueChange: async v => _embeddingAllowTruncation.Value = v);

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Embeddings",
                        props: TestId("ai-embedding-run"),
                        disabled: _embeddingProcessing.Value || string.IsNullOrWhiteSpace(_embeddingInput.Value),
                        onClick: GenerateEmbeddingsAsync);

                    if (_embeddingProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_embeddingError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-embedding-error"), content: view =>
                    {
                        view.Text([Alert.Description], _embeddingError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_embeddingResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-embedding-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Result");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _embeddingResult.Value);
                    });
                }

                RenderAIStatus(view, _embeddingStatus, "ai-embedding-status");
            });
        });
    }

    private async Task GenerateEmbeddingsAsync()
    {
        using var _ = _embeddingProcessing.AsToken();
        _embeddingError.Value = null;
        _embeddingResult.Value = null;
        _embeddingStatus.Value = null;

        try
        {
            var model = Enum.Parse<EmbeddingModel>(_embeddingModel.Value);
            var type = Enum.Parse<EmbeddingType>(_embeddingType.Value);
            using var generator = new EmbeddingGenerator(model);

            var embeddings = await generator.GenerateEmbeddingsAsync(new EmbeddingGeneratorConfig
            {
                Inputs = [_embeddingInput.Value],
                Type = type,
                AllowTruncation = _embeddingAllowTruncation.Value
            });

            if (embeddings.Count > 0)
            {
                var embedding = embeddings[0];
                var preview = string.Join(", ", embedding.Take(10).Select(v => v.ToString("F4")));
                var declared = EmbeddingGenerator.GetCapabilities(model).EmbeddingVectorSize;
                _embeddingResult.Value = $"Vector dimension: {embedding.Length} (model declares {declared}, max {generator.MaxInputCount} inputs per request)\nFirst 10 values: [{preview}, ...]";
                _embeddingStatus.Value = CheckEmbedding(embeddings.Count, embedding, declared);
            }
            else
            {
                _embeddingError.Value = "The model returned no embedding";
                _embeddingStatus.Value = FailStatus("the model returned no embedding");
            }
        }
        catch (Exception ex)
        {
            _embeddingError.Value = ex.Message;
            _embeddingStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderWebSearcherCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Web Searcher");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _webSearcherModel.Value,
                        options: GetModelOptions<WebSearcherModel>(),
                        onValueChange: async v => _webSearcherModel.Value = v ?? _webSearcherModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Query");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "Query",
                        value: _webSearcherQuery.Value,
                        onValueChange: async v => _webSearcherQuery.Value = v ?? "");
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Max Results");
                    view.TextField(
                        [Input.Default, "w-24"],
                        ariaLabel: "Max Results",
                        value: _webSearcherMaxResults.Value.ToString(),
                        type: "number",
                        onValueChange: async v =>
                        {
                            if (int.TryParse(v, out var num) && num > 0)
                            {
                                _webSearcherMaxResults.Value = num;
                            }
                        });
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Search",
                        props: TestId("ai-web-searcher-run"),
                        disabled: _webSearcherProcessing.Value || string.IsNullOrWhiteSpace(_webSearcherQuery.Value),
                        onClick: SearchWebAsync);

                    if (_webSearcherProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_webSearcherError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-web-searcher-error"), content: view =>
                    {
                        view.Text([Alert.Description], _webSearcherError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_webSearcherResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-web-searcher-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Results");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _webSearcherResult.Value);
                    });
                }

                RenderAIStatus(view, _webSearcherStatus, "ai-web-searcher-status");
            });
        });
    }

    private async Task SearchWebAsync()
    {
        using var _ = _webSearcherProcessing.AsToken();
        _webSearcherError.Value = null;
        _webSearcherResult.Value = null;
        _webSearcherStatus.Value = null;

        try
        {
            var model = Enum.Parse<WebSearcherModel>(_webSearcherModel.Value);
            using var searcher = new WebSearcher(model);
            var maxResults = _webSearcherMaxResults.Value;

            var results = await searcher.SearchPagesAsync(new SearchConfig
            {
                Query = _webSearcherQuery.Value,
                MaxResults = maxResults
            });

            var output = $"Found {results.Count} results:\n";

            foreach (var result in results)
            {
                output += $"\n• {result.Title}\n  {result.Url}\n";
            }

            _webSearcherResult.Value = output;
            _webSearcherStatus.Value = CheckWebSearch(results, maxResults);
        }
        catch (Exception ex)
        {
            _webSearcherError.Value = ex.Message;
            _webSearcherStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderWebScraperCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Web Scraper");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _webScraperModel.Value,
                        options: GetModelOptions<WebScraperModel>(),
                        onValueChange: async v => _webScraperModel.Value = v ?? _webScraperModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "URL");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "URL",
                        value: _webScraperUrl.Value,
                        onValueChange: async v => _webScraperUrl.Value = v ?? "");
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Output Format");
                    view.Select(
                        ariaLabel: "Output Format",
                        value: _webScraperOutputFormat.Value,
                        options: GetModelOptions<WebScraperOutputFormat>(),
                        onValueChange: async v => _webScraperOutputFormat.Value = v ?? _webScraperOutputFormat.Value);
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Scrape",
                        props: TestId("ai-web-scraper-run"),
                        disabled: _webScraperProcessing.Value || string.IsNullOrWhiteSpace(_webScraperUrl.Value),
                        onClick: ScrapeWebAsync);

                    if (_webScraperProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_webScraperError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-web-scraper-error"), content: view =>
                    {
                        view.Text([Alert.Description], _webScraperError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_webScraperResult.Value))
                {
                    view.Box([Card.Elevated, "mt-4 p-4 max-h-96 overflow-auto"], props: TestId("ai-web-scraper-result"), content: view =>
                    {
                        view.Text([Text.BodyStrong, "mb-2"], "Scraped Content");
                        view.Text([Text.Body, "whitespace-pre-wrap text-sm"], _webScraperResult.Value);
                    });
                }

                RenderAIStatus(view, _webScraperStatus, "ai-web-scraper-status");
            });
        });
    }

    private async Task ScrapeWebAsync()
    {
        using var _ = _webScraperProcessing.AsToken();
        _webScraperError.Value = null;
        _webScraperResult.Value = null;
        _webScraperStatus.Value = null;

        try
        {
            var model = Enum.Parse<WebScraperModel>(_webScraperModel.Value);
            var outputFormat = Enum.Parse<WebScraperOutputFormat>(_webScraperOutputFormat.Value);
            var scraper = new WebScraper(model);

            var page = await scraper.ScrapeSinglePageAsync(new SinglePageScrapeConfig
            {
                Url = _webScraperUrl.Value,
                OutputFormat = outputFormat
            });

            _webScraperResult.Value = $"Title: {page.Title}\n\n{page.Content}";
            _webScraperStatus.Value = CheckScrapedPage(page);
        }
        catch (Exception ex)
        {
            _webScraperError.Value = ex.Message;
            _webScraperStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderRerankerCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Reranker");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _rerankerModel.Value,
                        options: GetModelOptions<RerankModel>(),
                        onValueChange: async v => _rerankerModel.Value = v ?? _rerankerModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Query");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "Query",
                        value: _rerankerQuery.Value,
                        onValueChange: async v => _rerankerQuery.Value = v ?? "");
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Documents (one per line)");
                    view.TextArea(
                        [Textarea.Default, "min-h-[120px]"],
                        ariaLabel: "Documents (one per line)",
                        value: _rerankerDocuments.Value,
                        onValueChange: async v => _rerankerDocuments.Value = v ?? "");
                });

                view.Checkbox([Checkbox.Default],
                    label: "Allow truncation (Voyage scores an over-long document on its head instead of refusing it)",
                    value: _rerankerAllowTruncation.Value,
                    onValueChange: async v => _rerankerAllowTruncation.Value = v);

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Rerank",
                        props: TestId("ai-reranker-run"),
                        disabled: _rerankerProcessing.Value || string.IsNullOrWhiteSpace(_rerankerQuery.Value) || string.IsNullOrWhiteSpace(_rerankerDocuments.Value),
                        onClick: RerankDocumentsAsync);

                    if (_rerankerProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_rerankerError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-reranker-error"), content: view =>
                    {
                        view.Text([Alert.Description], _rerankerError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_rerankerResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-reranker-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Ranked Results");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _rerankerResult.Value);
                    });
                }

                RenderAIStatus(view, _rerankerStatus, "ai-reranker-status");
            });
        });
    }

    private async Task RerankDocumentsAsync()
    {
        using var _ = _rerankerProcessing.AsToken();
        _rerankerError.Value = null;
        _rerankerResult.Value = null;
        _rerankerStatus.Value = null;

        try
        {
            var model = Enum.Parse<RerankModel>(_rerankerModel.Value);
            using var reranker = new Reranker(model);

            var documents = _rerankerDocuments.Value
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(d => d.Trim())
                .Where(d => !string.IsNullOrEmpty(d))
                .ToList();

            var items = await reranker.RerankAsync(new RerankerConfig { Documents = documents, Query = _rerankerQuery.Value, AllowTruncation = _rerankerAllowTruncation.Value });

            var output = "";

            foreach (var item in items)
            {
                output += $"{item.Index + 1}. Score: {item.Score:F4} - {documents[item.Index]}\n";
            }

            _rerankerResult.Value = output;
            _rerankerStatus.Value = CheckRerank(items, documents.Count);
        }
        catch (Exception ex)
        {
            _rerankerError.Value = ex.Message;
            _rerankerStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderImageGeneratorCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Image Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _imageGeneratorModel.Value,
                        options: GetModelOptions<ImageGeneratorModel>(),
                        onValueChange: async v => _imageGeneratorModel.Value = v ?? _imageGeneratorModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Prompt");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Prompt",
                        value: _imageGeneratorPrompt.Value,
                        onValueChange: async v => _imageGeneratorPrompt.Value = v ?? "");
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Negative Prompt (optional)");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "Negative Prompt (optional)",
                        value: _imageGeneratorNegativePrompt.Value,
                        onValueChange: async v => _imageGeneratorNegativePrompt.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Width");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Width",
                            value: _imageGeneratorWidth.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num > 0)
                                {
                                    _imageGeneratorWidth.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Height");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Height",
                            value: _imageGeneratorHeight.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num > 0)
                                {
                                    _imageGeneratorHeight.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Seed (0 = random)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Seed (0 = random)",
                            value: _imageGeneratorSeed.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num))
                                {
                                    _imageGeneratorSeed.Value = num;
                                }
                            });
                    });
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Steps (0 = auto)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Steps (0 = auto)",
                            value: _imageGeneratorSteps.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num >= 0)
                                {
                                    _imageGeneratorSteps.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Quality");
                        view.Select(
                            ariaLabel: "Quality",
                            value: _imageGeneratorQuality.Value,
                            options: GetModelOptions<ImageQuality>(),
                            onValueChange: async v => _imageGeneratorQuality.Value = v ?? _imageGeneratorQuality.Value);
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Background");
                        view.Select(
                            ariaLabel: "Background",
                            value: _imageGeneratorBackground.Value,
                            options: GetModelOptions<ImageBackground>(),
                            onValueChange: async v => _imageGeneratorBackground.Value = v ?? _imageGeneratorBackground.Value);
                    });
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "w-24"], content: view =>
                    {
                        view.Text([FormField.Label], "Count (1-4)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Count (1-4)",
                            value: _imageGeneratorCount.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num >= 1 && num <= 4)
                                {
                                    _imageGeneratorCount.Value = num;
                                }
                            });
                    });
                });

                view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                {
                    view.Checkbox(
                        [Checkbox.Default],
                        value: _imageGeneratorUpsamplePrompt.Value,
                        onValueChange: async v => _imageGeneratorUpsamplePrompt.Value = v,
                        label: "Upsample Prompt");
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Input Image (optional)");

                    view.FileUpload(
                        [FileUpload.Zone.Base],
                        accept: ["image/*"],
                        multiple: false,
                        onUploadComplete: async args =>
                        {
                            if (args.LocalTempFilePath == null)
                            {
                                return;
                            }

                            var input = new UploadedInput(await File.ReadAllBytesAsync(args.LocalTempFilePath), args.MimeType);

                            lock (_uploadedInputLock)
                            {
                                _imageGeneratorInputImage = input;
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                                _imageGeneratorInputImageName.Value = args.FileName;
#pragma warning restore IKON019
                            }
                        },
                        content: view =>
                        {
                            view.Column([Layout.Column.Center], content: view =>
                            {
                                view.Icon([Media.PlaceholderIcon], name: "image");
                                view.Text([Text.Body], "Upload input image");
                            });
                        });

                    if (!string.IsNullOrEmpty(_imageGeneratorInputImageName.Value))
                    {
                        view.Row([Layout.Row.InlineCenter, "mt-2 flex-wrap"], content: view =>
                        {
                            view.Text([Text.Caption], _imageGeneratorInputImageName.Value);
                            view.Button(
                                [Button.OutlineMd, Button.Icon],
                                ariaLabel: "Clear input image",
                                onClick: async () =>
                                {
                                    lock (_uploadedInputLock)
                                    {
                                        _imageGeneratorInputImage = null;
                                        _imageGeneratorInputImageName.Value = "";
                                    }
                                },
                                content: v => v.Icon([Icon.Default], name: "x"));
                        });
                    }
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Image",
                        props: TestId("ai-image-generator-run"),
                        disabled: _imageGeneratorProcessing.Value || string.IsNullOrWhiteSpace(_imageGeneratorPrompt.Value),
                        onClick: GenerateImageAsync);

                    if (_imageGeneratorProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_imageGeneratorDownloadUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            props: TestId("ai-image-generator-result"),
                            href: _imageGeneratorDownloadUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Image");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_imageGeneratorError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-image-generator-error"), content: view =>
                    {
                        view.Text([Alert.Description], _imageGeneratorError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_imageGeneratorProvenance.Value))
                {
                    view.Text([Text.Caption, "mt-4"], _imageGeneratorProvenance.Value, props: TestId("ai-image-generator-provenance"));
                }

                RenderAIStatus(view, _imageGeneratorStatus, "ai-image-generator-status");

                if (_imageGeneratorResultDataUrls.Value.Count > 0)
                {
                    view.Flex(["mt-4 flex-wrap gap-4"], content: view =>
                    {
                        foreach (var dataUrl in _imageGeneratorResultDataUrls.Value)
                        {
                            view.Image(["self-start max-w-full h-auto rounded-lg border border-secondary",
                                    _imageGeneratorResultDataUrls.Value.Count > 1 ? "max-h-[400px]" : ""],
                                src: dataUrl,
                                alt: "Generated image");
                        }
                    });
                }
            });
        });
    }

    // A Full marking must be backed by a pixel mark the detector actually finds; anything short of
    // Full is honest only when IKON's metadata packet is really there. A provider's own manifest is kept
    // byte for byte, so neither of IKON's marks may be there and the manifest's AI declaration must be.
    // ReadMetadataMark returns any XMP packet, a provider's included, so IKON's is told apart by its namespace
    private static string DescribeImageProvenance(ProvenanceMarking marking, byte[] imageData)
    {
        var score = ImageProvenance.MeasureInvisibleMark(imageData);
        var metadata = ImageProvenance.ReadMetadataMark(imageData);
        var hasMetadata = metadata?.Contains("https://ikonai.com/ns/provenance/", StringComparison.Ordinal) == true;
        var hasProviderManifest = CarriesAIGeneratedC2paManifest(imageData);
        var consistent = marking switch
        {
            ProvenanceMarking.Full => hasMetadata && score >= ImageProvenance.DetectionThreshold,
            ProvenanceMarking.MetadataOnly => hasMetadata,
            ProvenanceMarking.ProviderManifest => !hasMetadata && score < ImageProvenance.DetectionThreshold && hasProviderManifest,
            _ => false
        };

        return $"{(consistent ? "PASS" : "FAIL")} Provenance: {marking}, invisible mark z={score:F1} (threshold {ImageProvenance.DetectionThreshold:F0}), metadata mark {(hasMetadata ? "present" : "missing")}, provider C2PA manifest {(hasProviderManifest ? "present" : "missing")}, support {ImageProvenance.GetMarkingSupport(imageData)}";
    }

    // Ikon.AI's own manifest reader is internal, so this looks for the C2PA JUMBF label and the IPTC source
    // type a generator's manifest declares anywhere in the file. "rainedAlgorithmicMedia" also matches the
    // composite form, compositeWithTrainedAlgorithmicMedia, as the reader's own search does
    private static bool CarriesAIGeneratedC2paManifest(byte[] imageData)
    {
        var bytes = imageData.AsSpan();
        return bytes.IndexOf("c2pa"u8) >= 0 && bytes.IndexOf("rainedAlgorithmicMedia"u8) >= 0;
    }

    private async Task GenerateImageAsync()
    {
        using var _ = _imageGeneratorProcessing.AsToken();
        _imageGeneratorError.Value = null;
        _imageGeneratorResult.Value = null;
        _imageGeneratorDownloadUrl.Value = null;
        _imageGeneratorProvenance.Value = null;
        _imageGeneratorStatus.Value = null;
        _imageGeneratorResultDataUrls.Value = [];

        try
        {
            var model = Enum.Parse<ImageGeneratorModel>(_imageGeneratorModel.Value);
            using var generator = new ImageGenerator(model);
            var requestedCount = _imageGeneratorCount.Value;

            var config = new ImageGeneratorConfig
            {
                Prompt = _imageGeneratorPrompt.Value,
                NegativePrompt = _imageGeneratorNegativePrompt.Value,
                Width = _imageGeneratorWidth.Value,
                Height = _imageGeneratorHeight.Value,
                Seed = _imageGeneratorSeed.Value,
                Steps = _imageGeneratorSteps.Value,
                Quality = Enum.Parse<ImageQuality>(_imageGeneratorQuality.Value),
                Background = Enum.Parse<ImageBackground>(_imageGeneratorBackground.Value),
                UpsamplePrompt = _imageGeneratorUpsamplePrompt.Value,
                Count = requestedCount
            };

            if (_imageGeneratorInputImage is { } inputImage)
            {
                config.InputImages.Add(new InputImage
                {
                    Data = inputImage.Data,
                    MimeType = inputImage.MimeType,
                    Type = InputImageType.Normal
                });
            }

            var results = await generator.GenerateImageAsync(config);

            if (results.Count > 0)
            {
                var image = results[0];
                var imageData = await image.GetDataAsync();
                _imageGeneratorResult.Value = $"Generated {results.Count} image(s)";
                _imageGeneratorProvenance.Value = DescribeImageProvenance(image.Provenance, imageData);

                var dataUrls = new List<string>();
                var images = new List<(ImageGeneratorResult Result, byte[] Data)>();

                foreach (var r in results)
                {
                    var bytes = await r.GetDataAsync();
                    images.Add((r, bytes));
                    dataUrls.Add($"data:{r.MimeType};base64,{Convert.ToBase64String(bytes)}");
                }

                _imageGeneratorResultDataUrls.Value = dataUrls;
                _imageGeneratorResultDataUrls.NotifyUpdate();

                var ext = image.MimeType == MimeTypes.ImagePng ? "png" : "jpg";
                _imageGeneratorDownloadUrl.Value = await UploadForDownloadAsync($"generated-image.{ext}", imageData, image.MimeType);
                _imageGeneratorStatus.Value = CheckGeneratedImages(images, requestedCount);
            }
            else
            {
                _imageGeneratorStatus.Value = FailStatus("the model returned no image");
            }
        }
        catch (Exception ex)
        {
            _imageGeneratorError.Value = ex.Message;
            _imageGeneratorStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderMusicGeneratorCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Music Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _musicModel.Value,
                        options: GetModelOptions<MusicGeneratorModel>(),
                        onValueChange: async v => _musicModel.Value = v ?? _musicModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Prompt");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Prompt",
                        value: _musicPrompt.Value,
                        onValueChange: async v => _musicPrompt.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        var supportsDuration = TryGetMusicCapabilities(_musicModel.Value)?.SupportsDurationControl ?? true;

                        view.Text([FormField.Label], "Duration (seconds)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Duration (seconds)",
                            value: _musicDuration.Value.ToString("F0"),
                            type: "number",
                            disabled: !supportsDuration,
                            onValueChange: async v =>
                            {
                                if (double.TryParse(v, out var num) && num > 0)
                                {
                                    _musicDuration.Value = num;
                                }
                            });

                        if (!supportsDuration)
                        {
                        }
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Adherence (0-1, editing)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Adherence (0-1, editing)",
                            value: _musicStrength.Value.ToString("F2"),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (double.TryParse(v, out var num) && num is >= 0 and <= 1)
                                {
                                    _musicStrength.Value = num;
                                }
                            });
                    });
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Input Audio (optional, for audio-to-audio editing)");

                    view.FileUpload(
                        [FileUpload.Zone.Base],
                        accept: ["audio/*"],
                        multiple: false,
                        onUploadComplete: async args =>
                        {
                            if (args.LocalTempFilePath == null)
                            {
                                return;
                            }

                            var input = new UploadedInput(await File.ReadAllBytesAsync(args.LocalTempFilePath), args.MimeType);

                            lock (_uploadedInputLock)
                            {
                                _musicInputAudio = input;
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                                _musicInputAudioName.Value = args.FileName;
#pragma warning restore IKON019
                            }
                        },
                        content: view =>
                        {
                            view.Column([Layout.Column.Center], content: view =>
                            {
                                view.Icon([Media.PlaceholderIcon], name: "music");
                                view.Text([Text.Body], "Upload input clip");
                            });
                        });

                    if (!string.IsNullOrEmpty(_musicInputAudioName.Value))
                    {
                        view.Row([Layout.Row.InlineCenter, "mt-2 flex-wrap"], content: view =>
                        {
                            view.Text([Text.Caption], _musicInputAudioName.Value);
                            view.Button(
                                [Button.OutlineMd, Button.Icon],
                                ariaLabel: "Clear input audio",
                                onClick: async () =>
                                {
                                    lock (_uploadedInputLock)
                                    {
                                        _musicInputAudio = null;
                                        _musicInputAudioName.Value = "";
                                    }
                                },
                                content: v => v.Icon([Icon.Default], name: "x"));
                        });
                    }
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Music",
                        props: TestId("ai-music-run"),
                        disabled: _musicProcessing.Value || string.IsNullOrWhiteSpace(_musicPrompt.Value),
                        onClick: GenerateMusicAsync);

                    if (_musicProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_musicDownloadUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _musicDownloadUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Audio");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_musicError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-music-error"), content: view =>
                    {
                        view.Text([Alert.Description], _musicError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_musicResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-music-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Music Generated");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _musicResult.Value);
                    });
                }

                RenderAIStatus(view, _musicStatus, "ai-music-status");
            });
        });
    }

    private async Task GenerateMusicAsync()
    {
        using var busyToken = _musicProcessing.AsToken();
        _musicError.Value = null;
        _musicResult.Value = null;
        _musicDownloadUrl.Value = null;
        _musicStatus.Value = null;

        try
        {
            var model = Enum.Parse<MusicGeneratorModel>(_musicModel.Value);
            using var generator = new MusicGenerator(model);

            var config = new MusicGeneratorConfig
            {
                Prompt = _musicPrompt.Value,
                DurationSeconds = _musicDuration.Value
            };

            if (_musicInputAudio is { } inputAudio)
            {
                config.InputAudios.Add(new InputAudio
                {
                    Data = inputAudio.Data,
                    MimeType = inputAudio.MimeType,
                    Strength = _musicStrength.Value
                });
            }

            if (generator.SupportsStreaming)
            {
                await StreamMusicAsync(generator, config);
                return;
            }

            var result = await generator.GenerateMusicFileAsync(config);
            var musicData = await result.GetDataAsync();

            if (musicData.Length == 0)
            {
                _musicError.Value = "The model returned no audio";
                _musicStatus.Value = FailStatus("the model returned no audio");
                return;
            }

            var ext = result.MimeType switch
            {
                "audio/mpeg" => "mp3",
                "audio/wav" or "audio/x-wav" => "wav",
                "audio/ogg" => "ogg",
                _ => "bin"
            };

            var musicMark = MediaProvenance.ReadMetadataMark(musicData);
            _musicResult.Value = $"Generated {result.DurationSeconds:F1}s of audio ({musicData.Length} bytes, {result.MimeType})\nProvenance: {result.Provenance}, metadata mark {(string.IsNullOrEmpty(musicMark) ? "missing" : "present")}";
            _musicDownloadUrl.Value = await UploadForDownloadAsync($"generated-music.{ext}", musicData, result.MimeType);
            _musicStatus.Value = CheckAudioFile("music", result.MimeType, musicData.Length, result.DurationSeconds);
        }
        catch (Exception ex)
        {
            _musicError.Value = ex.Message;
            _musicStatus.Value = FailStatus(ex.Message);
        }
    }

    private static MusicGeneratorCapabilities? TryGetMusicCapabilities(string modelName)
    {
        return Enum.TryParse<MusicGeneratorModel>(modelName, out var model)
            ? MusicGenerator.GetCapabilities(model)
            : null;
    }

    private async Task StreamMusicAsync(MusicGenerator generator, MusicGeneratorConfig config)
    {
        var samples = await PlayGeneratedAudioAsync(generator.GenerateMusicAsync(config), "music");

        if (samples.Count == 0)
        {
            _musicError.Value = "The model returned no audio";
            _musicStatus.Value = FailStatus("the model returned no audio");
            return;
        }

        var durationSeconds = (double)samples.Count / generator.SampleRate / generator.ChannelCount;

        using var wav = new WavFile(generator.SampleRate, generator.ChannelCount, WavFile.SampleFormat.Float);
        wav.AddSamples(samples.ToArray());

        // Streamed chunks carry no container and so no mark; the WAV built from them is marked here
        var marked = MediaProvenance.Apply(wav.AsArray(), _musicModel.Value, out var marking);

        _musicResult.Value = $"Streamed {durationSeconds:F1}s of audio at {generator.SampleRate}Hz, {generator.ChannelCount}ch (played live)\nProvenance (MediaProvenance.Apply on the saved WAV): {marking}";
        _musicDownloadUrl.Value = await UploadForDownloadAsync("generated-music.wav", marked, MimeTypes.AudioXWav);
        _musicStatus.Value = CheckStreamedAudio("music", samples, generator.SampleRate, generator.ChannelCount);
    }

    /// <summary>Plays generated audio live as it arrives and returns every sample for the download.</summary>
    /// <remarks>The buffer-ahead is far beyond any generation's length, so playout never holds the generator back and the result appears as soon as generation ends.</remarks>
    private async Task<List<float>> PlayGeneratedAudioAsync(IAsyncEnumerable<AudioChunk> chunks, string slot)
    {
        var samples = new List<float>();
        LiveAudioPlayback? live = null;
        bool playing = true;

        try
        {
            await foreach (var audio in chunks)
            {
                live ??= Audio.PlayLive(MediaTargets.Everyone, audio.SampleRate, audio.ChannelCount, new PlayOptions { Slot = slot }, maxBufferAhead: TimeSpan.FromMinutes(10));

                if (playing)
                {
                    playing = await live.WriteAsync(audio.Samples);
                }

                samples.AddRange(audio.Samples);
            }
        }
        finally
        {
            live?.Complete();
        }

        return samples;
    }

    private void RenderSpeechGeneratorCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Speech Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _speechGeneratorModel.Value,
                        options: GetModelOptions<SpeechGeneratorModel>(),
                        onValueChange: async v =>
                        {
                            if (v != null && v != _speechGeneratorModel.Value)
                            {
#pragma warning disable IKON019 // the model picks the card's one shared SpeechGenerator and its voice list
                                _speechGeneratorModel.Value = v;
#pragma warning restore IKON019
                                UpdateSpeechGeneratorVoiceIds();
                            }
                        });
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Text");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Text",
                        value: _speechGeneratorText.Value,
                        onValueChange: async v => _speechGeneratorText.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Voice");
                        var voiceOptions = _speechGeneratorVoiceIds.Value
                            .Select(v => new SelectOption(v, v))
                            .ToList();
                        view.Select(
                            ariaLabel: "Voice",
                            value: _speechGeneratorVoiceId.Value,
                            options: voiceOptions,
#pragma warning disable IKON019 // the model picks the card's one shared SpeechGenerator and its voice list
                            onValueChange: async v => _speechGeneratorVoiceId.Value = v ?? _speechGeneratorVoiceId.Value);
#pragma warning restore IKON019
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Language (optional)");
                        view.TextField(
                            [Input.Default],
                            value: _speechGeneratorLanguage.Value,
                            placeholder: "e.g. en-US",
                            onValueChange: async v => _speechGeneratorLanguage.Value = v ?? "");
                    });
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Instructions (optional)");
                    view.TextField(
                        [Input.Default],
                        value: _speechGeneratorInstructions.Value,
                        placeholder: "e.g., Speak like a friendly assistant",
                        onValueChange: async v => _speechGeneratorInstructions.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Speech",
                        props: TestId("ai-speech-generator-run"),
                        disabled: _speechGeneratorProcessing.Value || string.IsNullOrWhiteSpace(_speechGeneratorText.Value),
                        onClick: GenerateSpeechAsync);

                    if (_speechGeneratorProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_speechGeneratorDownloadUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _speechGeneratorDownloadUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Audio");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_speechGeneratorError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-speech-generator-error"), content: view =>
                    {
                        view.Text([Alert.Description], _speechGeneratorError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_speechGeneratorResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-speech-generator-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Audio Generated");
                        view.Text([Alert.Description], _speechGeneratorResult.Value);
                    });
                }

                RenderAIStatus(view, _speechGeneratorStatus, "ai-speech-generator-status");
            });
        });
    }

    private void UpdateSpeechGeneratorVoiceIds()
    {
        try
        {
            var model = Enum.Parse<SpeechGeneratorModel>(_speechGeneratorModel.Value);
            _speechGenerator?.Dispose();
            _speechGenerator = new SpeechGenerator(model);
            _speechGeneratorVoiceIds.Value = _speechGenerator.VoiceIds;

            if (_speechGeneratorVoiceIds.Value.Count > 0)
            {
                _speechGeneratorVoiceId.Value = _speechGeneratorVoiceIds.Value[0];
            }
        }
        catch (Exception ex)
        {
            _speechGeneratorError.Value = $"Failed to load voice IDs: {ex.Message}";
        }
    }

    private async Task GenerateSpeechAsync()
    {
        using var _ = _speechGeneratorProcessing.AsToken();
        _speechGeneratorError.Value = null;
        _speechGeneratorResult.Value = null;
        _speechGeneratorDownloadUrl.Value = null;
        _speechGeneratorStatus.Value = null;

        try
        {
            var model = Enum.Parse<SpeechGeneratorModel>(_speechGeneratorModel.Value);

            if (_speechGenerator == null || _speechGeneratorModel.Value != model.ToString())
            {
                _speechGenerator?.Dispose();
                _speechGenerator = new SpeechGenerator(model);
            }

            var config = new SpeechGeneratorConfig
            {
                Text = _speechGeneratorText.Value,
                VoiceId = _speechGeneratorVoiceId.Value,
                Language = _speechGeneratorLanguage.Value,
                Instructions = _speechGeneratorInstructions.Value
            };

            var allSamples = await PlayGeneratedAudioAsync(_speechGenerator.GenerateSpeechAsync(config), "speech");

            var sampleRate = _speechGenerator.SampleRate;
            var channelCount = _speechGenerator.ChannelCount;
            _speechGeneratorResult.Value = $"Generated {(float)allSamples.Count / sampleRate:F1}s of audio at {sampleRate}Hz";

            if (allSamples.Count > 0)
            {
                var wav = new WavFile(sampleRate, channelCount, WavFile.SampleFormat.Float);
                wav.AddSamples(allSamples.ToArray());
                _speechGeneratorDownloadUrl.Value = await UploadForDownloadAsync("speech.wav", wav.AsArray(), MimeTypes.AudioXWav);
            }

            _speechGeneratorStatus.Value = CheckStreamedAudio("speech", allSamples, sampleRate, channelCount);
        }
        catch (Exception ex)
        {
            _speechGeneratorError.Value = ex.Message;
            _speechGeneratorStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderSpeechRecognizerCard(UIView view)
    {
        var isContinuous = _speechRecognizerContinuous.Value;

        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Speech Recognizer");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _speechRecognizerModel.Value,
                        options: GetSpeechRecognizerModelOptions(isContinuous),
#pragma warning disable IKON019 // the instance-wide microphone pipeline and its one recognizer read these settings outside any client scope
                        onValueChange: async v => _speechRecognizerModel.Value = v ?? _speechRecognizerModel.Value);
#pragma warning restore IKON019
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Language");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "Language",
                        value: _speechRecognizerLanguage.Value,
#pragma warning disable IKON019 // the instance-wide microphone pipeline and its one recognizer read these settings outside any client scope
                        onValueChange: async v => _speechRecognizerLanguage.Value = v ?? "");
#pragma warning restore IKON019
                });

                view.Row([Layout.Row.InlineCenter, "mb-4 flex-wrap"], content: view =>
                {
                    view.Switch(
                        [Switch.Default],
                        value: isContinuous,
                        onValueChange: value =>
                        {
#pragma warning disable IKON019 // the instance-wide microphone pipeline and its one recognizer read these settings outside any client scope
                            _speechRecognizerContinuous.Value = value;
#pragma warning restore IKON019

                            var options = GetSpeechRecognizerModelOptions(value);
                            if (options.All(o => o.Value != _speechRecognizerModel.Value) && options.Count > 0)
                            {
                                _speechRecognizerModel.Value = options[0].Value;
                            }

                            return Task.CompletedTask;
                        },
                        content: view => view.SwitchThumb([Switch.Thumb]),
                        label: "Continuous");
                });

                RenderSpeechRecognizerCapabilities(view, isContinuous);

                if (isContinuous)
                {
                    view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                    {
                        // Colour states the CLIENT truth (stamped on the press); the label states what
                        // the SERVER observed. In a validation harness the two agreeing is the check —
                        // elsewhere the label would be a needless round trip.
                        view.CaptureButton(
                            [Button.PrimaryMd, MicButton.States],
                            kind: MediaCaptureKind.Audio,
                            text: _speechRecognizerRecording.Value ? "Stop Recording" : "Start Recording",
                            captureMode: MediaCaptureButtonMode.Toggle,
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = true,
                                NoiseSuppression = true,
                                EchoCancellation = true,
                            },
                            onCaptureStart: async e =>
                            {
                                _speechRecognizerRecording.Value = true;
                                _speechRecognizerResult.Value = null;
                                _speechRecognizerError.Value = null;
                                StartContinuousRecognition();
                            },
                            onCaptureStop: async e =>
                            {
                                _speechRecognizerRecording.Value = false;
                                StopContinuousRecognition();
                            });

                        view.Button(
                            [Button.PrimaryMd],
                            text: "Recognize from Sample Audio",
                            props: TestId("ai-speech-recognizer-sample"),
                            disabled: _speechRecognizerProcessing.Value || _speechRecognizerRecording.Value,
                            onClick: RecognizeFromSampleAsync);

                        if (_speechRecognizerRecording.Value)
                        {
                            view.Text([Text.Caption], "Listening...");
                        }

                        if (_speechRecognizerProcessing.Value)
                        {
                            view.Box([Icon.Spinner]);
                        }
                    });
                }
                else
                {
                    view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                    {
                        // Colour states the CLIENT truth (stamped on the press); the label states what
                        // the SERVER observed. In a validation harness the two agreeing is the check —
                        // elsewhere the label would be a needless round trip.
                        view.CaptureButton(
                            [Button.PrimaryMd, MicButton.States],
                            kind: MediaCaptureKind.Audio,
                            text: _speechRecognizerRecording.Value ? "Recording..." : "Hold to Record",
                            captureMode: MediaCaptureButtonMode.Hold,
                            audioOptions: new ClientAudioCaptureOptions
                            {
                                AutoGainControl = true,
                                NoiseSuppression = true,
                                EchoCancellation = true,
                            },
                            onCaptureStart: async e =>
                            {
                                _speechRecognizerRecording.Value = true;
                                _speechRecognizerResult.Value = null;
                                _speechRecognizerError.Value = null;
                                _speechRecognizerStatus.Value = null;
                            },
                            onCaptureStop: async e =>
                            {
                                _speechRecognizerRecording.Value = false;
                            });

                        view.Button(
                            [Button.PrimaryMd],
                            text: "Recognize from Sample Audio",
                            props: TestId("ai-speech-recognizer-sample"),
                            disabled: _speechRecognizerProcessing.Value || _speechRecognizerRecording.Value,
                            onClick: RecognizeFromSampleAsync);

                        if (_speechRecognizerProcessing.Value)
                        {
                            view.Box([Icon.Spinner]);
                        }
                    });
                }

                if (!string.IsNullOrEmpty(_speechRecognizerError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-speech-recognizer-error"), content: view =>
                    {
                        view.Text([Alert.Description], _speechRecognizerError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_speechRecognizerResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-speech-recognizer-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Recognized Text");
                        view.Text([Alert.Description], _speechRecognizerResult.Value);

                        if (!string.IsNullOrEmpty(_speechRecognizerDetail.Value))
                        {
                            view.Text([Alert.Description, "mt-2 whitespace-pre-wrap"], _speechRecognizerDetail.Value, props: TestId("ai-speech-recognizer-detail"));
                        }
                    });
                }

                RenderAIStatus(view, _speechRecognizerStatus, "ai-speech-recognizer-status");

                if (!string.IsNullOrEmpty(_speechRecognizerEvents.Value))
                {
                    view.Text([Text.Caption, "mt-2 whitespace-pre-wrap"], _speechRecognizerEvents.Value, props: TestId("ai-speech-recognizer-events"));
                }
            });
        });
    }

    private async Task ProcessSpeechRecognizerBufferAsync(string streamKey, SpeechRecognizerBuffer buffer)
    {
        _speechRecognizerBuffers.Remove(streamKey);

        if (buffer.Samples.Count == 0)
        {
            _speechRecognizerError.Value = "No audio recorded";
            return;
        }

        using var _ = _speechRecognizerProcessing.AsToken();
        _speechRecognizerError.Value = null;
        _speechRecognizerResult.Value = null;
        _speechRecognizerDetail.Value = null;
        _speechRecognizerStatus.Value = null;

        try
        {
            var model = Enum.Parse<SpeechRecognizerModel>(_speechRecognizerModel.Value);
            _speechRecognizerInstance?.Dispose();
            _speechRecognizerInstance = new SpeechRecognizer(model);

            var timestamps = GetRequestableTimestamps(model);
            var diarize = _speechRecognizerDiarize.Value && SpeechRecognizer.GetCapabilities(model).SupportsDiarization;

            var transcript = await _speechRecognizerInstance.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig
            {
                Language = _speechRecognizerLanguage.Value,
                SampleRate = buffer.SampleRate,
                ChannelCount = buffer.ChannelCount,
                Samples = buffer.Samples.ToArray(),
                Timestamps = timestamps,
                Diarize = diarize
            });

            _speechRecognizerDetail.Value = DescribeTranscriptDetail(transcript, timestamps, diarize);
            _speechRecognizerResult.Value = string.IsNullOrWhiteSpace(transcript.Text) ? "(No speech detected)" : transcript.Text;
            _speechRecognizerStatus.Value = CheckTranscript(transcript);
        }
        catch (Exception ex)
        {
            _speechRecognizerError.Value = ex.Message;
            _speechRecognizerStatus.Value = FailStatus(ex.Message);
        }
    }

    private static SpeechTimestamps GetRequestableTimestamps(SpeechRecognizerModel model)
    {
        var capabilities = SpeechRecognizer.GetCapabilities(model);
        var timestamps = SpeechTimestamps.None;

        if (capabilities.SupportsWordTimestamps)
        {
            timestamps |= SpeechTimestamps.Word;
        }

        if (capabilities.SupportsSegmentTimestamps)
        {
            timestamps |= SpeechTimestamps.Segment;
        }

        return timestamps;
    }

    // A granularity the model declared and was asked for must come back filled; an empty list there
    // is the silent failure this line exists to catch
    private static string DescribeTranscriptDetail(Transcript transcript, SpeechTimestamps requested, bool diarized)
    {
        var failures = new List<string>();

        if (requested.HasFlag(SpeechTimestamps.Word) && transcript.Words.Count == 0 && !string.IsNullOrWhiteSpace(transcript.Text))
        {
            failures.Add("word timestamps were requested but none came back");
        }

        if (requested.HasFlag(SpeechTimestamps.Segment) && transcript.Segments.Count == 0 && !string.IsNullOrWhiteSpace(transcript.Text))
        {
            failures.Add("segment timestamps were requested but none came back");
        }

        for (var i = 1; i < transcript.Words.Count; i++)
        {
            if (transcript.Words[i].Start < transcript.Words[i - 1].Start)
            {
                failures.Add($"word {i} starts before word {i - 1}");
                break;
            }
        }

        var firstWords = string.Join(", ", transcript.Words.Take(4).Select(w =>
            $"'{w.Text}'@{w.Start.TotalSeconds:F2}-{w.End.TotalSeconds:F2}s" + (string.IsNullOrEmpty(w.Speaker) ? "" : $" [{w.Speaker}]")));
        var speakers = transcript.Words.Select(w => w.Speaker).Concat(transcript.Segments.Select(s => s.Speaker))
            .Where(s => !string.IsNullOrEmpty(s)).Distinct().Count();

        var detail = $"Requested {requested}{(diarized ? " + diarization" : "")}: {transcript.Words.Count} words, {transcript.Segments.Count} segments"
            + (diarized ? $", {speakers} speaker(s)" : "")
            + $", duration {transcript.Duration.TotalSeconds:F2}s, language '{transcript.Language}', confidence {(transcript.Confidence > 0 ? transcript.Confidence.ToString("F2") : "not reported")}"
            + (firstWords.Length > 0 ? $"\nFirst words: {firstWords}" : "");

        return failures.Count > 0 ? $"FAIL: {string.Join("; ", failures)}\n{detail}" : $"PASS {detail}";
    }

    private void RenderSpeechRecognizerCapabilities(UIView view, bool isContinuous)
    {
        if (!Enum.TryParse<SpeechRecognizerModel>(_speechRecognizerModel.Value, out var model))
        {
            return;
        }

        var capabilities = SpeechRecognizer.GetCapabilities(model);

        view.Text([Text.Caption],
            $"Capabilities: words {capabilities.SupportsWordTimestamps}, segments {capabilities.SupportsSegmentTimestamps}, diarization {capabilities.SupportsDiarization}, continuous {capabilities.SupportsContinuousRecognition}, turn detection {capabilities.TurnDetection}, endpointing {capabilities.Endpointing}, end-of-turn confidence {capabilities.ReportsEndOfTurnConfidence}");

        if (!isContinuous)
        {
            view.Checkbox([Checkbox.Default],
                label: capabilities.SupportsDiarization ? "Diarize (label each word with a speaker)" : "Diarize (not supported by this model)",
                value: _speechRecognizerDiarize.Value && capabilities.SupportsDiarization,
                disabled: !capabilities.SupportsDiarization,
#pragma warning disable IKON019 // the instance-wide microphone pipeline and its one recognizer read these settings outside any client scope
                onValueChange: async v => _speechRecognizerDiarize.Value = v);
#pragma warning restore IKON019
            return;
        }

        view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
        {
            if (capabilities.Endpointing.HasFlag(SpeechEndpointing.Silence))
            {
                var range = capabilities.RangeOf(SpeechEndpointing.Silence);

                view.Box([FormField.Root, "flex-1 min-w-40"], content: view =>
                {
                    view.Text([FormField.Label], range.IsKnown
                        ? $"End-of-turn silence ms ({range.Minimum:F0}-{range.Maximum:F0}, 0 = model default)"
                        : "End-of-turn silence ms (0 = model default)");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "End-of-turn silence ms",
                        value: _speechRecognizerEndOfTurnSilenceMs.Value.ToString(),
                        type: "number",
                        onValueChange: async v =>
                        {
                            if (int.TryParse(v, out var ms) && ms >= 0)
                            {
                                _speechRecognizerEndOfTurnSilenceMs.Value = ms;
                            }
                        });
                });
            }

            if (capabilities.Endpointing.HasFlag(SpeechEndpointing.ConfidenceThreshold))
            {
                view.Box([FormField.Root, "flex-1 min-w-40"], content: view =>
                {
                    view.Text([FormField.Label], "End-of-turn confidence threshold (0-1, 0 = model default)");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "End-of-turn confidence threshold (0-1, 0 = model default)",
                        value: _speechRecognizerEndOfTurnConfidence.Value.ToString("F2"),
                        type: "number",
                        onValueChange: async v =>
                        {
                            if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var threshold) && threshold is >= 0 and <= 1)
                            {
                                _speechRecognizerEndOfTurnConfidence.Value = threshold;
                            }
                        });
                });
            }
        });
    }

    private void StartContinuousRecognition()
    {
        _speechRecognizerChannel = Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions
        {
            SingleReader = true
        });
        _speechRecognizerCts = new CancellationTokenSource();
        _speechRecognizerResult.Value = null;
        _speechRecognizerDetail.Value = null;
        _speechRecognizerError.Value = null;
        _speechRecognizerStatus.Value = null;

        _ = RunContinuousRecognitionAsync(_speechRecognizerCts.Token);
    }

    private void StopContinuousRecognition()
    {
        _speechRecognizerChannel?.Writer.TryComplete();
        _speechRecognizerCts?.Cancel();
        _speechRecognizerChannel = null;
        _speechRecognizerCts = null;
    }

    private async Task RunContinuousRecognitionAsync(CancellationToken cancellationToken)
    {
        try
        {
            var model = Enum.Parse<SpeechRecognizerModel>(_speechRecognizerModel.Value);
            _speechRecognizerInstance?.Dispose();
            _speechRecognizerInstance = new SpeechRecognizer(model);

            ISpeechRecognizer recognizer = _speechRecognizerInstance;

            if (!_speechRecognizerInstance.SupportsContinuousRecognition)
            {
                recognizer = new SpeechRecognizerAdapter(_speechRecognizerInstance);
            }

            var streamInfo = _speechRecognizerStreamInfo.Values.FirstOrDefault();
            var sampleRate = streamInfo.SampleRate > 0 ? streamInfo.SampleRate : 16000;
            var channelCount = streamInfo.ChannelCount > 0 ? streamInfo.ChannelCount : 1;

            var config = new RecognizeContinuousSpeechConfig
            {
                Language = _speechRecognizerLanguage.Value,
                SampleRate = sampleRate,
                ChannelCount = channelCount
            };

            // The adapter stands in for a batch-only model and takes none of the endpointing fields;
            // each field is only set where the model declares it, because setting one it lacks throws
            if (ReferenceEquals(recognizer, _speechRecognizerInstance))
            {
                var endpointing = recognizer.Endpointing;

                if (recognizer.SupportsWordTimestamps)
                {
                    config = config with { Timestamps = SpeechTimestamps.Word };
                }

                if (_speechRecognizerEndOfTurnSilenceMs.Value > 0 && endpointing.HasFlag(SpeechEndpointing.Silence))
                {
                    config = config with { EndOfTurnSilence = TimeSpan.FromMilliseconds(_speechRecognizerEndOfTurnSilenceMs.Value) };
                }

                if (_speechRecognizerEndOfTurnConfidence.Value > 0 && endpointing.HasFlag(SpeechEndpointing.ConfidenceThreshold))
                {
                    config = config with { EndOfTurnConfidenceThreshold = _speechRecognizerEndOfTurnConfidence.Value };
                }
            }

            var finals = 0;
            var endsOfTurn = 0;
            var words = 0;
            var lastEndOfTurnConfidence = 0.0;
            _speechRecognizerEvents.Value = $"Continuous on {model}: waiting for events (turn detection {recognizer.TurnDetection}, endpointing {recognizer.Endpointing})";

            await foreach (var transcriptEvent in recognizer.RecognizeContinuousSpeechAsync(config, _speechRecognizerChannel!.Reader.ReadAllAsync(cancellationToken), cancellationToken))
            {
                if (transcriptEvent.IsFinal)
                {
                    finals++;
                    words += transcriptEvent.Words.Count;
                }

                if (transcriptEvent.IsEndOfTurn)
                {
                    endsOfTurn++;
                    lastEndOfTurnConfidence = transcriptEvent.EndOfTurnConfidence;
                }

                var confidence = recognizer.ReportsEndOfTurnConfidence ? $"{lastEndOfTurnConfidence:F2}" : "not reported";
                _speechRecognizerEvents.Value = $"Continuous on {model}: {finals} final(s), {endsOfTurn} end(s) of turn (last confidence {confidence}), {words} timed word(s); last event [{transcriptEvent.Start.TotalSeconds:F2}-{transcriptEvent.End.TotalSeconds:F2}s] final={transcriptEvent.IsFinal} endOfTurn={transcriptEvent.IsEndOfTurn}";

                if (string.IsNullOrWhiteSpace(transcriptEvent.Text))
                {
                    continue;
                }

                if (string.IsNullOrEmpty(_speechRecognizerResult.Value))
                {
                    _speechRecognizerResult.Value = transcriptEvent.Text;
                }
                else
                {
                    _speechRecognizerResult.Value += " " + transcriptEvent.Text;
                }
            }

            SetContinuousRecognitionStatus(cancellationToken, null);
        }
        catch (OperationCanceledException)
        {
            // Stop ends a continuous recognition by cancelling it, so this is its normal end
            SetContinuousRecognitionStatus(cancellationToken, null);
        }
        catch (Exception ex)
        {
            _speechRecognizerError.Value = ex.Message;
            SetContinuousRecognitionStatus(cancellationToken, ex.Message);
        }
    }

    private void SetContinuousRecognitionStatus(CancellationToken cancellationToken, string? failure)
    {
        // A Stop followed by a new Start leaves the status to the new recognition
        if (_speechRecognizerCts != null && _speechRecognizerCts.Token != cancellationToken)
        {
            return;
        }

        _speechRecognizerStatus.Value = failure != null
            ? FailStatus(failure)
            : CheckTranscript(new Transcript { Text = _speechRecognizerResult.Value ?? "" });
    }

    private async Task RecognizeFromSampleAsync()
    {
        using var _ = _speechRecognizerProcessing.AsToken();
        _speechRecognizerError.Value = null;
        _speechRecognizerResult.Value = null;
        _speechRecognizerDetail.Value = null;
        _speechRecognizerStatus.Value = null;

        try
        {
            var audioPath = Path.Combine(app.PrivateDirectory, "audio.raw");
            var rawBytes = await File.ReadAllBytesAsync(audioPath);
            var samples = AudioUtils.ConvertPcm16ToFloat(rawBytes);

            var model = Enum.Parse<SpeechRecognizerModel>(_speechRecognizerModel.Value);
            _speechRecognizerInstance?.Dispose();
            _speechRecognizerInstance = new SpeechRecognizer(model);

            var timestamps = GetRequestableTimestamps(model);
            var diarize = _speechRecognizerDiarize.Value && SpeechRecognizer.GetCapabilities(model).SupportsDiarization;

            var transcript = await _speechRecognizerInstance.RecognizeBatchSpeechAsync(new RecognizeSpeechConfig
            {
                Language = _speechRecognizerLanguage.Value,
                SampleRate = 16000,
                ChannelCount = 1,
                Samples = samples,
                Timestamps = timestamps,
                Diarize = diarize
            });

            _speechRecognizerDetail.Value = DescribeTranscriptDetail(transcript, timestamps, diarize);
            _speechRecognizerResult.Value = string.IsNullOrWhiteSpace(transcript.Text) ? "(No speech detected)" : transcript.Text;
            _speechRecognizerStatus.Value = CheckTranscript(transcript);
        }
        catch (Exception ex)
        {
            _speechRecognizerError.Value = ex.Message;
            _speechRecognizerStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderOCRCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "OCR");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _ocrModel.Value,
                        options: GetModelOptions<OCRModel>(),
                        onValueChange: async v => _ocrModel.Value = v ?? _ocrModel.Value);
                });

                view.FileUpload(
                    [FileUpload.Zone.Base],
                    accept: ["image/*", ".pdf"],
                    multiple: false,
                    onUploadComplete: async args =>
                    {
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                        _ocrFileName.Value = args.FileName;
#pragma warning restore IKON019
                        _ocrFilePath = args.LocalTempFilePath;
                    },
                    content: view =>
                    {
                        view.Column([Layout.Column.Center], content: view =>
                        {
                            view.Icon([Media.PlaceholderIcon], name: "upload");
                            view.Text([Text.Body], string.IsNullOrEmpty(_ocrFileName.Value) ? "Upload image or PDF" : _ocrFileName.Value);
                            view.Text([Text.Caption], "Images or PDF files");
                        });
                    });

                view.Row([Layout.Row.Md, "mt-4 items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Extract from Upload",
                        disabled: _ocrProcessing.Value || string.IsNullOrEmpty(_ocrFilePath),
                        onClick: PerformOCRAsync);

                    view.Button(
                        [Button.PrimaryMd],
                        text: "Extract from Sample PDF",
                        props: TestId("ai-ocr-sample"),
                        disabled: _ocrProcessing.Value,
                        onClick: PerformOCRFromSampleAsync);

                    if (_ocrProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_ocrDownloadUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _ocrDownloadUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Full Text");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_ocrError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-ocr-error"), content: view =>
                    {
                        view.Text([Alert.Description], _ocrError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_ocrResult.Value))
                {
                    view.Box([Card.Elevated, "mt-4 p-4 max-h-96 overflow-auto"], props: TestId("ai-ocr-result"), content: view =>
                    {
                        view.Text([Text.BodyStrong, "mb-2"], "Extracted Text");
                        view.Text([Text.Body, "whitespace-pre-wrap"], _ocrResult.Value);
                    });
                }

                RenderAIStatus(view, _ocrStatus, "ai-ocr-status");
            });
        });
    }

    private async Task PerformOCRAsync()
    {
        if (string.IsNullOrEmpty(_ocrFilePath) || !File.Exists(_ocrFilePath))
        {
            _ocrError.Value = "File not found";
            return;
        }

        using var _ = _ocrProcessing.AsToken();
        _ocrError.Value = null;
        _ocrResult.Value = null;
        _ocrDownloadUrl.Value = null;
        _ocrFullResult = null;
        _ocrStatus.Value = null;

        try
        {
            var model = Enum.Parse<OCRModel>(_ocrModel.Value);
            var ocr = new OCR(model);

            var data = await File.ReadAllBytesAsync(_ocrFilePath);
            var result = await ocr.AnalyzeDocumentAsync(new OCRConfig { Data = data });

            await SetOCRResultAsync(result.Text);
            _ocrStatus.Value = CheckOCR(result);
        }
        catch (Exception ex)
        {
            _ocrError.Value = ex.Message;
            _ocrStatus.Value = FailStatus(ex.Message);
        }
    }

    private async Task PerformOCRFromSampleAsync()
    {
        using var _ = _ocrProcessing.AsToken();
        _ocrError.Value = null;
        _ocrResult.Value = null;
        _ocrDownloadUrl.Value = null;
        _ocrFullResult = null;
        _ocrStatus.Value = null;

        try
        {
            var model = Enum.Parse<OCRModel>(_ocrModel.Value);
            var ocr = new OCR(model);

            var samplePath = Path.Combine(app.PrivateDirectory, "sample.pdf");
            var data = await File.ReadAllBytesAsync(samplePath);
            var result = await ocr.AnalyzeDocumentAsync(new OCRConfig { Data = data });

            await SetOCRResultAsync(result.Text);
            _ocrStatus.Value = CheckOCR(result);
        }
        catch (Exception ex)
        {
            _ocrError.Value = ex.Message;
            _ocrStatus.Value = FailStatus(ex.Message);
        }
    }

    private async Task SetOCRResultAsync(string fullText)
    {
        _ocrFullResult = fullText;
        var lines = fullText.Split('\n');

        if (lines.Length > 20)
        {
            _ocrResult.Value = string.Join('\n', lines.Take(20)) + "\n...";
            var textBytes = Encoding.UTF8.GetBytes(fullText);
            _ocrDownloadUrl.Value = await UploadForDownloadAsync("ocr-result.txt", textBytes, MimeTypes.TextPlain);
        }
        else
        {
            _ocrResult.Value = fullText;
        }
    }

    private void RenderFileConverterCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "File Converter");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _fileConverterModel.Value,
                        options: GetModelOptions<FileConverterModel>(),
                        onValueChange: async v => _fileConverterModel.Value = v ?? _fileConverterModel.Value);
                });

                view.FileUpload(
                    [FileUpload.Zone.Base],
                    accept: [".docx", ".doc", ".xlsx", ".xls", ".pptx", ".ppt", ".txt", ".html"],
                    multiple: false,
                    onUploadComplete: async args =>
                    {
                        if (args.LocalTempFilePath is not { } path)
                        {
                            return;
                        }

                        lock (_uploadedInputLock)
                        {
                            _fileConverterFile = new UploadedFile(path, args.FileName, args.MimeType);
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                            _fileConverterFileName.Value = args.FileName;
#pragma warning restore IKON019
                        }

                        _fileConverterResult.Value = null;
                    },
                    content: view =>
                    {
                        view.Column([Layout.Column.Center], content: view =>
                        {
                            view.Icon([Media.PlaceholderIcon], name: "file-text");
                            view.Text([Text.Body], string.IsNullOrEmpty(_fileConverterFileName.Value) ? "Upload document" : _fileConverterFileName.Value);
                            view.Text([Text.Caption], ".docx, .xlsx, .pptx, .txt, .html");
                        });
                    });

                view.Row([Layout.Row.Md, "mt-4 items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Convert from Upload",
                        disabled: _fileConverterProcessing.Value || _fileConverterFile == null,
                        onClick: ConvertFileAsync);

                    view.Button(
                        [Button.PrimaryMd],
                        text: "Convert from Sample PPTX",
                        props: TestId("ai-file-converter-sample"),
                        disabled: _fileConverterProcessing.Value,
                        onClick: async () =>
                        {
                            lock (_uploadedInputLock)
                            {
                                _fileConverterFile = new UploadedFile(Path.Combine(app.PrivateDirectory, "sample.pptx"), "sample.pptx", "application/vnd.openxmlformats-officedocument.presentationml.presentation");
                                _fileConverterFileName.Value = "sample.pptx";
                            }

                            await ConvertFileAsync();
                        });

                    if (_fileConverterProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_fileConverterDownloadUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _fileConverterDownloadUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open PDF");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_fileConverterError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-file-converter-error"), content: view =>
                    {
                        view.Text([Alert.Description], _fileConverterError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_fileConverterResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-file-converter-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Conversion Complete");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _fileConverterResult.Value);
                    });
                }

                RenderAIStatus(view, _fileConverterStatus, "ai-file-converter-status");
            });
        });
    }

    private async Task ConvertFileAsync()
    {
        if (_fileConverterFile is not { } file || !File.Exists(file.Path))
        {
            _fileConverterError.Value = "File not found";
            return;
        }

        using var _ = _fileConverterProcessing.AsToken();
        _fileConverterError.Value = null;
        _fileConverterResult.Value = null;
        _fileConverterDownloadUrl.Value = null;
        _fileConverterStatus.Value = null;

        try
        {
            var model = Enum.Parse<FileConverterModel>(_fileConverterModel.Value);
            var converter = new FileConverter(model);

            var data = await File.ReadAllBytesAsync(file.Path);
            var result = await converter.ConvertToPdfAsync(new FileConverterConfig { Data = data, FileName = file.Name });

            // OpenReadAsync rather than GetDataAsync: the stream form is the one to use when the bytes are
            // passed on, and reading it here is what proves it against a real Data- or Url-delivered result
            byte[] resultData;
            long? declaredLength;

            await using (var payload = await result.OpenReadAsync())
            {
                declaredLength = payload.Length;
                using var buffer = new MemoryStream();
                await payload.Content.CopyToAsync(buffer);
                resultData = buffer.ToArray();
            }

            var isPdf = resultData.Length >= 4 && resultData[0] == '%' && resultData[1] == 'P' && resultData[2] == 'D' && resultData[3] == 'F';

            if (!isPdf)
            {
                _fileConverterError.Value = $"FAIL: the converted payload ({resultData.Length} bytes, {result.MimeType}) does not start with %PDF";
                _fileConverterStatus.Value = FailStatus($"the converted payload ({resultData.Length} bytes, {result.MimeType}) does not start with %PDF");
                return;
            }

            if (declaredLength is { } length && length != resultData.Length)
            {
                _fileConverterError.Value = $"FAIL: ResultPayloadStream.Length said {length} bytes but {resultData.Length} were read";
                _fileConverterStatus.Value = FailStatus($"ResultPayloadStream.Length said {length} bytes but {resultData.Length} were read");
                return;
            }

            _fileConverterResult.Value = $"Converted to {result.Name} ({resultData.Length / 1024} KB)\nRead through OpenReadAsync: {(result.Data != null ? "in Data" : "as a file")}, stream length {(declaredLength?.ToString() ?? "not declared")}, starts with %PDF";
            _fileConverterDownloadUrl.Value = await UploadForDownloadAsync("converted.pdf", resultData, MimeTypes.ApplicationPdf);
            _fileConverterStatus.Value = CheckConvertedPdf(resultData);
        }
        catch (Exception ex)
        {
            _fileConverterError.Value = ex.Message;
            _fileConverterStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderVideoGeneratorCard(UIView view)
    {
        var videoModel = Enum.TryParse<VideoGeneratorModel>(_videoGeneratorModel.Value, out var vm) ? vm : VideoGeneratorModel.GrokImagineVideo15Lite;
        var videoCapabilities = VideoGenerator.GetCapabilities(videoModel);

        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Video Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _videoGeneratorModel.Value,
                        options: GetModelOptions<VideoGeneratorModel>(),
                        onValueChange: async v => _videoGeneratorModel.Value = v ?? _videoGeneratorModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Prompt");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Prompt",
                        value: _videoGeneratorPrompt.Value,
                        onValueChange: async v => _videoGeneratorPrompt.Value = v ?? "");
                });

                if (videoCapabilities.SupportsNegativePrompt)
                {
                    view.Box([FormField.Root], content: view =>
                    {
                        view.Text([FormField.Label], "Negative Prompt (optional)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Negative Prompt (optional)",
                            value: _videoGeneratorNegativePrompt.Value,
                            onValueChange: async v => _videoGeneratorNegativePrompt.Value = v ?? "");
                    });
                }

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Length (seconds)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Length (seconds)",
                            value: _videoGeneratorLength.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num > 0)
                                {
                                    _videoGeneratorLength.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Resolution");
                        view.Select(
                            ariaLabel: "Resolution",
                            value: _videoGeneratorResolution.Value,
                            options: GetModelOptions<VideoGeneratorResolution>(),
                            onValueChange: async v => _videoGeneratorResolution.Value = v ?? _videoGeneratorResolution.Value);
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Aspect Ratio");
                        view.Select(
                            ariaLabel: "Aspect Ratio",
                            value: _videoGeneratorAspectRatio.Value,
                            options: GetModelOptions<VideoGeneratorAspectRatio>(),
                            onValueChange: async v => _videoGeneratorAspectRatio.Value = v ?? _videoGeneratorAspectRatio.Value);
                    });

                    if (videoCapabilities.SupportsSeed)
                    {
                        view.Box([FormField.Root, "flex-1"], content: view =>
                        {
                            view.Text([FormField.Label], "Seed (0 = random)");
                            view.TextField(
                                [Input.Default],
                                ariaLabel: "Seed (0 = random)",
                                value: _videoGeneratorSeed.Value.ToString(),
                                type: "number",
                                onValueChange: async v =>
                                {
                                    if (int.TryParse(v, out var num))
                                    {
                                        _videoGeneratorSeed.Value = num;
                                    }
                                });
                        });
                    }
                });

                if (videoCapabilities.SupportsAudio)
                {
                    view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                    {
                        view.Checkbox(
                            [Checkbox.Default],
                            value: _videoGeneratorGenerateAudio.Value,
                            onValueChange: async v => _videoGeneratorGenerateAudio.Value = v,
                            label: "Generate Audio");
                    });
                }

                if (videoCapabilities.SupportsImageToVideo)
                {
                    view.Box([FormField.Root], content: view =>
                    {
                        view.Text([FormField.Label], "Input Image (optional, for image-to-video)");

                        view.FileUpload(
                            [FileUpload.Zone.Base],
                            accept: ["image/*"],
                            multiple: false,
                            onUploadComplete: async args =>
                            {
                                if (args.LocalTempFilePath == null)
                                {
                                    return;
                                }

                                var input = new UploadedInput(await File.ReadAllBytesAsync(args.LocalTempFilePath), args.MimeType);

                                lock (_uploadedInputLock)
                                {
                                    _videoGeneratorInputImage = input;
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                                    _videoGeneratorInputImageName.Value = args.FileName;
#pragma warning restore IKON019
                                }
                            },
                            content: view =>
                            {
                                view.Column([Layout.Column.Center], content: view =>
                                {
                                    view.Icon([Media.PlaceholderIcon], name: "image");
                                    view.Text([Text.Body], "Upload input image");
                                });
                            });

                        if (!string.IsNullOrEmpty(_videoGeneratorInputImageName.Value))
                        {
                            view.Row([Layout.Row.InlineCenter, "mt-2 flex-wrap"], content: view =>
                            {
                                view.Text([Text.Caption], _videoGeneratorInputImageName.Value);
                                view.Button(
                                    [Button.OutlineMd, Button.Icon],
                                    ariaLabel: "Clear input image",
                                    onClick: async () =>
                                    {
                                        lock (_uploadedInputLock)
                                        {
                                            _videoGeneratorInputImage = null;
                                            _videoGeneratorInputImageName.Value = "";
                                        }
                                    },
                                    content: v => v.Icon([Icon.Default], name: "x"));
                            });
                        }
                    });
                }

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Video",
                        props: TestId("ai-video-generator-run"),
                        disabled: _videoGeneratorProcessing.Value || string.IsNullOrWhiteSpace(_videoGeneratorPrompt.Value),
                        onClick: GenerateVideoAsync);

                    if (_videoGeneratorProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_videoGeneratorResultUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _videoGeneratorResultUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Video");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_videoGeneratorError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-video-generator-error"), content: view =>
                    {
                        view.Text([Alert.Description], _videoGeneratorError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_videoGeneratorResultUrl.Value))
                {
                    view.Box([Media.VideoContainer, "mt-4"], props: TestId("ai-video-generator-result"), content: view =>
                    {
                        view.VideoUrlPlayer(
                            ["w-full h-full"],
                            url: _videoGeneratorResultUrl.Value,
                            controls: true,
                            loop: false,
                            muted: false,
                            playsInline: true);
                    });
                }

                RenderAIStatus(view, _videoGeneratorStatus, "ai-video-generator-status");
            });
        });
    }

    private async Task GenerateVideoAsync()
    {
        using var _ = _videoGeneratorProcessing.AsToken();
        _videoGeneratorError.Value = null;
        _videoGeneratorResultUrl.Value = null;
        _videoGeneratorStatus.Value = null;

        try
        {
            var model = Enum.Parse<VideoGeneratorModel>(_videoGeneratorModel.Value);
            var resolution = Enum.Parse<VideoGeneratorResolution>(_videoGeneratorResolution.Value);
            var aspectRatio = Enum.Parse<VideoGeneratorAspectRatio>(_videoGeneratorAspectRatio.Value);
            var length = _videoGeneratorLength.Value;
            using var generator = new VideoGenerator(model);

            var config = new VideoGeneratorConfig
            {
                Prompt = _videoGeneratorPrompt.Value,
                NegativePrompt = _videoGeneratorNegativePrompt.Value,
                Length = length,
                Resolution = resolution,
                AspectRatio = aspectRatio
            };

            if (_videoGeneratorSeed.Value > 0)
            {
                config = config with { Seed = _videoGeneratorSeed.Value };
            }

            if (_videoGeneratorGenerateAudio.Value)
            {
                config = config with { GenerateAudio = true };
            }

            if (_videoGeneratorInputImage is { } inputImage)
            {
                config.InputImages.Add(new InputImage
                {
                    Data = inputImage.Data,
                    MimeType = inputImage.MimeType
                });
            }

            var result = await generator.GenerateVideoAsync(config);

            _videoGeneratorResultUrl.Value = await result.GetLinkAsync();
            _videoGeneratorStatus.Value = await CheckGeneratedVideoAsync(_videoGeneratorResultUrl.Value, length, resolution);
        }
        catch (Exception ex)
        {
            _videoGeneratorError.Value = ex.Message;
            _videoGeneratorStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderSoundEffectGeneratorCard(UIView view)
    {
        var sfxModel = Enum.TryParse<SoundEffectGeneratorModel>(_soundEffectModel.Value, out var sm) ? sm : SoundEffectGeneratorModel.ElevenLabsV3;
        var sfxCapabilities = SoundEffectGenerator.GetCapabilities(sfxModel);

        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Sound Effect Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _soundEffectModel.Value,
                        options: GetModelOptions<SoundEffectGeneratorModel>(),
                        onValueChange: async v => _soundEffectModel.Value = v ?? _soundEffectModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Description");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Description",
                        value: _soundEffectPrompt.Value,
                        onValueChange: async v => _soundEffectPrompt.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Duration (seconds)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Duration (seconds)",
                            value: _soundEffectDuration.Value.ToString("F1"),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (double.TryParse(v, out var num) && num > 0)
                                {
                                    _soundEffectDuration.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], $"Prompt Influence ({_soundEffectPromptInfluence.Value:F1})");
                        view.Slider(
                            [Slider.Default],
                            value: [_soundEffectPromptInfluence.Value],
                            min: 0.0,
                            max: 1.0,
                            step: 0.1,
                            ariaLabel: "Prompt Influence",
                            onValueChange: async values => _soundEffectPromptInfluence.Value = values[0],
                            content: view =>
                            {
                                view.SliderTrack([Slider.Track], content: view => { view.SliderRange([Slider.Range]); });
                                view.SliderThumb([Slider.Thumb]);
                            });
                    });
                });

                if (sfxCapabilities.SupportsLooping)
                {
                    view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                    {
                        view.Checkbox(
                            [Checkbox.Default],
                            value: _soundEffectLoop.Value,
                            onValueChange: async v => _soundEffectLoop.Value = v,
                            label: "Loop");
                    });
                }

                view.Checkbox([Checkbox.Default],
                    label: "Buffered file (GenerateSoundEffectFileAsync, provider-marked WAV) instead of live streaming",
                    value: _soundEffectBuffered.Value,
                    onValueChange: async v => _soundEffectBuffered.Value = v);

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Sound Effect",
                        props: TestId("ai-sound-effect-run"),
                        disabled: _soundEffectProcessing.Value || string.IsNullOrWhiteSpace(_soundEffectPrompt.Value),
                        onClick: GenerateSoundEffectAsync);

                    if (_soundEffectProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_soundEffectDownloadUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _soundEffectDownloadUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Audio");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_soundEffectError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-sound-effect-error"), content: view =>
                    {
                        view.Text([Alert.Description], _soundEffectError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_soundEffectResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-sound-effect-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Sound Effect Generated");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _soundEffectResult.Value);
                    });
                }

                RenderAIStatus(view, _soundEffectStatus, "ai-sound-effect-status");
            });
        });
    }

    private async Task GenerateSoundEffectAsync()
    {
        using var _ = _soundEffectProcessing.AsToken();
        _soundEffectError.Value = null;
        _soundEffectResult.Value = null;
        _soundEffectDownloadUrl.Value = null;
        _soundEffectStatus.Value = null;

        try
        {
            var model = Enum.Parse<SoundEffectGeneratorModel>(_soundEffectModel.Value);
            using var generator = new SoundEffectGenerator(model);

            var config = new SoundEffectGeneratorConfig
            {
                Prompt = _soundEffectPrompt.Value,
                DurationSeconds = _soundEffectDuration.Value,
                PromptInfluence = _soundEffectPromptInfluence.Value,
                Loop = _soundEffectLoop.Value
            };

            if (_soundEffectBuffered.Value)
            {
                var file = await generator.GenerateSoundEffectFileAsync(config);
                var fileData = await file.GetDataAsync();
                var fileMark = MediaProvenance.ReadMetadataMark(fileData);
                _soundEffectResult.Value = $"Generated {file.DurationSeconds:F1}s audio ({fileData.Length} bytes, {file.MimeType}, {(file.Data != null ? "in Data" : "as a file")})\nProvenance: {file.Provenance}, metadata mark {(string.IsNullOrEmpty(fileMark) ? "missing" : "present")}";
                _soundEffectDownloadUrl.Value = await UploadForDownloadAsync("sound-effect.wav", fileData, file.MimeType);
                _soundEffectStatus.Value = CheckAudioFile("sound effect", file.MimeType, fileData.Length, file.DurationSeconds);
                return;
            }

            var allSamples = await PlayGeneratedAudioAsync(generator.GenerateSoundEffectAsync(config), "sound-effect");

            var durationSeconds = (float)allSamples.Count / generator.SampleRate / generator.ChannelCount;

            if (allSamples.Count == 0)
            {
                _soundEffectResult.Value = $"Generated {durationSeconds:F1}s audio";
                _soundEffectStatus.Value = FailStatus("the model returned no audio");
                return;
            }

            using var wav = new WavFile(generator.SampleRate, generator.ChannelCount, WavFile.SampleFormat.Float);
            wav.AddSamples(allSamples.ToArray());

            // Streamed chunks carry no container and so no mark; the WAV built from them is marked here
            var marked = MediaProvenance.Apply(wav.AsArray(), model.ToString(), out var marking);
            var readBack = MediaProvenance.ReadMetadataMark(marked);
            _soundEffectResult.Value = $"Generated {durationSeconds:F1}s audio\nProvenance (MediaProvenance.Apply on the saved WAV): {marking}, read back {(string.IsNullOrEmpty(readBack) ? "missing" : "present")}";
            _soundEffectDownloadUrl.Value = await UploadForDownloadAsync("sound-effect.wav", marked, MimeTypes.AudioXWav);
            _soundEffectStatus.Value = CheckStreamedAudio("sound effect", allSamples, generator.SampleRate, generator.ChannelCount);
        }
        catch (Exception ex)
        {
            _soundEffectError.Value = ex.Message;
            _soundEffectStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderVideoEnhancerCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Video Enhancer");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _videoEnhancerModel.Value,
                        options: GetModelOptions<VideoEnhancerModel>(),
                        onValueChange: async v => _videoEnhancerModel.Value = v ?? _videoEnhancerModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Video URL");
                    view.TextField(
                        [Input.Default],
                        value: _videoEnhancerVideoUrl.Value,
                        placeholder: "https://example.com/video.mp4",
                        onValueChange: async v => _videoEnhancerVideoUrl.Value = v ?? "");
                });

                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Target FPS (0 = auto)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Target FPS (0 = auto)",
                            value: _videoEnhancerTargetFps.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num >= 0)
                                {
                                    _videoEnhancerTargetFps.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Start Frame (0 = from start)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "Start Frame (0 = from start)",
                            value: _videoEnhancerStartFrame.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num >= 0)
                                {
                                    _videoEnhancerStartFrame.Value = num;
                                }
                            });
                    });

                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "End Frame (0 = to end)");
                        view.TextField(
                            [Input.Default],
                            ariaLabel: "End Frame (0 = to end)",
                            value: _videoEnhancerEndFrame.Value.ToString(),
                            type: "number",
                            onValueChange: async v =>
                            {
                                if (int.TryParse(v, out var num) && num >= 0)
                                {
                                    _videoEnhancerEndFrame.Value = num;
                                }
                            });
                    });
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Enhance Video",
                        disabled: _videoEnhancerProcessing.Value || string.IsNullOrWhiteSpace(_videoEnhancerVideoUrl.Value),
                        onClick: EnhanceVideoAsync);

                    view.Button(
                        [Button.PrimaryMd],
                        text: "Enhance Sample Video",
                        props: TestId("ai-video-enhancer-sample"),
                        disabled: _videoEnhancerProcessing.Value,
                        onClick: EnhanceSampleVideoAsync);

                    if (_videoEnhancerProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }

                    if (!string.IsNullOrEmpty(_videoEnhancerResultUrl.Value))
                    {
                        view.Button([Button.PrimaryMd],
                            href: _videoEnhancerResultUrl.Value,
                            target: "_blank",
                            content: v =>
                            {
                                v.Icon([Icon.Default, "mr-2"], name: "download");
                                v.Text(text: "Open Video");
                            });
                    }
                });

                if (!string.IsNullOrEmpty(_videoEnhancerError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-video-enhancer-error"), content: view =>
                    {
                        view.Text([Alert.Description], _videoEnhancerError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_videoEnhancerResultInfo.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-video-enhancer-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Enhancement Result");
                        view.Text([Alert.Description], _videoEnhancerResultInfo.Value);
                    });
                }

                RenderAIStatus(view, _videoEnhancerStatus, "ai-video-enhancer-status");

                if (!string.IsNullOrEmpty(_videoEnhancerResultUrl.Value))
                {
                    view.Box([Media.VideoContainer, "mt-4"], props: TestId("ai-video-enhancer-player"), content: view =>
                    {
                        view.VideoUrlPlayer(
                            ["w-full h-full"],
                            url: _videoEnhancerResultUrl.Value,
                            controls: true,
                            loop: false,
                            muted: false,
                            playsInline: true);
                    });
                }
            });
        });
    }

    private VideoEnhancerConfig BuildVideoEnhancerConfig()
    {
        return new VideoEnhancerConfig
        {
            TargetFps = _videoEnhancerTargetFps.Value > 0 ? _videoEnhancerTargetFps.Value : null,
            StartFrame = _videoEnhancerStartFrame.Value > 0 ? _videoEnhancerStartFrame.Value : null,
            EndFrame = _videoEnhancerEndFrame.Value > 0 ? _videoEnhancerEndFrame.Value : null
        };
    }

    // An enhancer or segmenter result's file is deleted after an hour. When IKON could not copy the clip, the link points
    // to the provider's own host, which the app's enforced content policy blocks. So the page plays the copy this method
    // writes to the app's public files
    private async Task<string> KeepProviderClipAsync(string path, string url)
    {
        await app.Files.Public.WriteFromUrlAsync(path, url);
        return await app.Files.Public.GetUrlAsync(path);
    }

    private void SetVideoEnhancerResultInfo(VideoEnhancerResult result)
    {
        var parts = new List<string>();

        if (result.OutputFps.HasValue)
        {
            parts.Add($"{result.OutputFps}fps");
        }

        if (result.OutputSizeBytes.HasValue)
        {
            parts.Add($"{result.OutputSizeBytes.Value / 1024}KB");
        }

        _videoEnhancerResultInfo.Value = parts.Count > 0 ? string.Join(", ", parts) : null;
    }

    private async Task EnhanceVideoAsync()
    {
        using var _ = _videoEnhancerProcessing.AsToken();
        _videoEnhancerError.Value = null;
        _videoEnhancerResultUrl.Value = null;
        _videoEnhancerResultInfo.Value = null;
        _videoEnhancerStatus.Value = null;

        try
        {
            var model = Enum.Parse<VideoEnhancerModel>(_videoEnhancerModel.Value);
            using var enhancer = new VideoEnhancer(model);

            var config = BuildVideoEnhancerConfig() with { Url = _videoEnhancerVideoUrl.Value };

            var result = await enhancer.EnhanceVideoAsync(config);

            _videoEnhancerResultUrl.Value = await KeepProviderClipAsync("validation/clips/enhanced.mp4", await result.GetLinkAsync());
            SetVideoEnhancerResultInfo(result);
            _videoEnhancerStatus.Value = await CheckEnhancedVideoAsync(result);
        }
        catch (Exception ex)
        {
            _videoEnhancerError.Value = ex.Message;
            _videoEnhancerStatus.Value = FailStatus(ex.Message);
        }
    }

    private async Task EnhanceSampleVideoAsync()
    {
        using var _ = _videoEnhancerProcessing.AsToken();
        _videoEnhancerError.Value = null;
        _videoEnhancerResultUrl.Value = null;
        _videoEnhancerResultInfo.Value = null;
        _videoEnhancerStatus.Value = null;

        try
        {
            var model = Enum.Parse<VideoEnhancerModel>(_videoEnhancerModel.Value);
            using var enhancer = new VideoEnhancer(model);

            var videoPath = Path.Combine(app.PrivateDirectory, "sample.mp4");
            var videoBytes = await File.ReadAllBytesAsync(videoPath);

            var config = BuildVideoEnhancerConfig() with
            {
                Data = videoBytes,
                MimeType = "video/mp4"
            };

            var result = await enhancer.EnhanceVideoAsync(config);

            _videoEnhancerResultUrl.Value = await KeepProviderClipAsync("validation/clips/enhanced.mp4", await result.GetLinkAsync());
            SetVideoEnhancerResultInfo(result);
            _videoEnhancerStatus.Value = await CheckEnhancedVideoAsync(result);
        }
        catch (Exception ex)
        {
            _videoEnhancerError.Value = ex.Message;
            _videoEnhancerStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderImageSegmenterCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], props: TestId("ai-segmenter-card"), content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Image Segmenter");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _imageSegmenterModel.Value,
                        options: GetModelOptions<ImageSegmenterModel>(),
                        onValueChange: async v => _imageSegmenterModel.Value = v ?? _imageSegmenterModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Prompt (concept to segment)");
                    view.TextField(
                        [Input.Default],
                        ariaLabel: "Prompt (concept to segment)",
                        value: _imageSegmenterPrompt.Value,
                        onValueChange: async v => _imageSegmenterPrompt.Value = v ?? "");
                });

                view.FileUpload(
                    [FileUpload.Zone.Base],
                    accept: ["image/*"],
                    multiple: false,
                    onUploadComplete: async args =>
                    {
                        if (args.LocalTempFilePath is not { } path)
                        {
                            return;
                        }

                        lock (_uploadedInputLock)
                        {
                            _imageSegmenterFile = new UploadedFile(path, args.FileName, args.MimeType);
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                            _imageSegmenterFileName.Value = args.FileName;
#pragma warning restore IKON019
                        }
                    },
                    content: view =>
                    {
                        view.Column([Layout.Column.Center], content: view =>
                        {
                            view.Icon([Media.PlaceholderIcon], name: "image");
                            view.Text([Text.Body], string.IsNullOrEmpty(_imageSegmenterFileName.Value) ? "Upload image" : _imageSegmenterFileName.Value);
                        });
                    });

                view.Row([Layout.Row.Md, "mt-4 items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Segment from Upload",
                        disabled: _imageSegmenterProcessing.Value || _imageSegmenterFile == null || string.IsNullOrWhiteSpace(_imageSegmenterPrompt.Value),
                        onClick: SegmentImageAsync);

                    view.Button(
                        [Button.PrimaryMd],
                        text: "Segment from Sample Image",
                        props: TestId("ai-segmenter-sample"),
                        disabled: _imageSegmenterProcessing.Value || string.IsNullOrWhiteSpace(_imageSegmenterPrompt.Value),
                        onClick: SegmentSampleImageAsync);

                    if (_imageSegmenterProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_imageSegmenterError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-segmenter-error"), content: view =>
                    {
                        view.Text([Alert.Description], _imageSegmenterError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_imageSegmenterResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-segmenter-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Result");
                        view.Text([Alert.Description, "whitespace-pre-wrap"], _imageSegmenterResult.Value);
                    });
                }

                RenderAIStatus(view, _imageSegmenterStatus, "ai-segmenter-status");

                if (_imageSegmenterImageDataUrls.Count > 0)
                {
                    view.Flex(["mt-4 flex-wrap gap-4"], content: view =>
                    {
                        foreach (var dataUrl in _imageSegmenterImageDataUrls)
                        {
                            view.Image(["self-start max-w-full h-auto max-h-[300px] rounded-lg border border-secondary"],
                                src: dataUrl,
                                alt: "Segmentation result");
                        }
                    });
                }
            });
        });
    }

    private async Task SegmentImageAsync()
    {
        if (_imageSegmenterFile is not { } file || !File.Exists(file.Path))
        {
            _imageSegmenterError.Value = "File not found";
            return;
        }

        await SegmentImageCoreAsync(file.Path, file.MimeType);
    }

    private async Task SegmentSampleImageAsync()
        => await SegmentImageCoreAsync(Path.Combine(app.PrivateDirectory, "santa.jpg"), MimeTypes.ImageJpeg);

    private async Task SegmentImageCoreAsync(string filePath, string mimeType)
    {
        using var _ = _imageSegmenterProcessing.AsToken();
        _imageSegmenterError.Value = null;
        _imageSegmenterResult.Value = null;
        _imageSegmenterStatus.Value = null;
        _imageSegmenterImageDataUrls.Clear();

        try
        {
            var model = Enum.Parse<ImageSegmenterModel>(_imageSegmenterModel.Value);
            using var segmenter = new ImageSegmenter(model);

            var data = await File.ReadAllBytesAsync(filePath);
            var result = await segmenter.SegmentImageAsync(new ImageSegmenterConfig
            {
                InputImage = new InputImage { Data = data, MimeType = mimeType },
                Prompt = _imageSegmenterPrompt.Value
            });

            var output = $"Found {result.Segments.Count} segment(s)";

            foreach (var segment in result.Segments.Where(s => s.Score != null))
            {
                output += $"\n  Score: {segment.Score:F3}";
            }

            _imageSegmenterResult.Value = output;

            var dataUrls = new List<string>();
            var masks = new List<(OutputImage Mask, byte[] Data)>();

            if (result.Preview != null)
            {
                dataUrls.Add($"data:{result.Preview.MimeType};base64,{Convert.ToBase64String(await result.Preview.GetDataAsync())}");
            }

            foreach (var segment in result.Segments)
            {
                var maskData = await segment.Mask.GetDataAsync();
                masks.Add((segment.Mask, maskData));
                dataUrls.Add($"data:{segment.Mask.MimeType};base64,{Convert.ToBase64String(maskData)}");
            }

            _imageSegmenterImageDataUrls.ReplaceAll(dataUrls);
            _imageSegmenterStatus.Value = CheckSegments(result, masks);
        }
        catch (Exception ex)
        {
            _imageSegmenterError.Value = ex.Message;
            _imageSegmenterStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderImageUpscalerCard(UIView view)
    {
        // Render must not throw on an unexpected selection, or it takes the whole tab down with it
        var selectedModel = Enum.TryParse<ImageUpscalerModel>(_imageUpscalerModel.Value, out var parsed)
            ? parsed
            : ImageUpscalerModel.SeedVr2;
        var capabilities = ImageUpscaler.GetCapabilities(selectedModel);

        view.Box([Card.Default, "p-6 mb-6"], props: TestId("ai-upscaler-card"), content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Image Upscaler");
            view.Text([Text.Caption, "mb-4"], $"Fidelity: {capabilities.Fidelity}");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Row([Layout.Row.Md, "flex-wrap"], content: view =>
                {
                    view.Box([FormField.Root, "flex-1"], content: view =>
                    {
                        view.Text([FormField.Label], "Model");
                        view.Select(
                            ariaLabel: "Model",
                            value: _imageUpscalerModel.Value,
                            options: GetModelOptions<ImageUpscalerModel>(),
                            onValueChange: async v => _imageUpscalerModel.Value = v ?? _imageUpscalerModel.Value);
                    });

                    if (capabilities.SupportsScaleFactor)
                    {
                        view.Box([FormField.Root, "flex-1"], content: view =>
                        {
                            view.Text([FormField.Label], $"Scale factor (max {capabilities.MaxScaleFactor})");
                            view.TextField(
                                [Input.Default],
                                ariaLabel: "Scale factor",
                                value: _imageUpscalerScaleFactor.Value.ToString(),
                                type: "number",
                                onValueChange: async v =>
                                {
                                    if (int.TryParse(v, out var num) && num > 0)
                                    {
                                        _imageUpscalerScaleFactor.Value = num;
                                    }
                                });
                        });
                    }

                    if (capabilities.SupportsCreativity)
                    {
                        view.Box([FormField.Root, "flex-1"], content: view =>
                        {
                            view.Text([FormField.Label], "Creativity (0-1)");
                            view.TextField(
                                [Input.Default],
                                ariaLabel: "Creativity (0-1)",
                                value: _imageUpscalerCreativity.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                type: "number",
                                onValueChange: async v =>
                                {
                                    if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var num) && num is >= 0 and <= 1)
                                    {
                                        _imageUpscalerCreativity.Value = num;
                                    }
                                });
                        });
                    }
                });

                view.FileUpload(
                    [FileUpload.Zone.Base],
                    accept: ["image/*"],
                    multiple: false,
                    onUploadComplete: async args =>
                    {
                        if (args.LocalTempFilePath is not { } path)
                        {
                            return;
                        }

                        lock (_uploadedInputLock)
                        {
                            _imageUpscalerFile = new UploadedFile(path, args.FileName, args.MimeType);
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                            _imageUpscalerFileName.Value = args.FileName;
#pragma warning restore IKON019
                        }
                    },
                    content: view =>
                    {
                        view.Column([Layout.Column.Center], content: view =>
                        {
                            view.Icon([Media.PlaceholderIcon], name: "image");
                            view.Text([Text.Body], string.IsNullOrEmpty(_imageUpscalerFileName.Value) ? "Upload image" : _imageUpscalerFileName.Value);
                        });
                    });

                view.Row([Layout.Row.Md, "mt-4 items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Upscale from Upload",
                        disabled: _imageUpscalerProcessing.Value || _imageUpscalerFile == null,
                        onClick: UpscaleImageAsync);

                    view.Button(
                        [Button.PrimaryMd],
                        text: "Upscale Sample Image",
                        props: TestId("ai-upscaler-sample"),
                        disabled: _imageUpscalerProcessing.Value,
                        onClick: UpscaleSampleImageAsync);

                    if (_imageUpscalerProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_imageUpscalerError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-upscaler-error"), content: view =>
                    {
                        view.Text([Alert.Description], _imageUpscalerError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_imageUpscalerResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-upscaler-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Result");
                        view.Text([Alert.Description], _imageUpscalerResult.Value);
                    });
                }

                RenderAIStatus(view, _imageUpscalerStatus, "ai-upscaler-status");

                if (!string.IsNullOrEmpty(_imageUpscalerImageDataUrl.Value))
                {
                    view.Image(["mt-4 self-start max-w-full h-auto max-h-[400px] rounded-lg border border-secondary"],
                        src: _imageUpscalerImageDataUrl.Value,
                        alt: "Upscaled image");
                }
            });
        });
    }

    private async Task UpscaleImageAsync()
    {
        if (_imageUpscalerFile is not { } file || !File.Exists(file.Path))
        {
            _imageUpscalerError.Value = "File not found";
            return;
        }

        await UpscaleImageCoreAsync(file.Path, file.MimeType);
    }

    private async Task UpscaleSampleImageAsync()
        => await UpscaleImageCoreAsync(Path.Combine(app.PrivateDirectory, "santa.jpg"), MimeTypes.ImageJpeg);

    private async Task UpscaleImageCoreAsync(string filePath, string mimeType)
    {
        using var _ = _imageUpscalerProcessing.AsToken();
        _imageUpscalerError.Value = null;
        _imageUpscalerResult.Value = null;
        _imageUpscalerImageDataUrl.Value = null;
        _imageUpscalerStatus.Value = null;

        try
        {
            var model = Enum.Parse<ImageUpscalerModel>(_imageUpscalerModel.Value);
            var capabilities = ImageUpscaler.GetCapabilities(model);
            using var imageUpscaler = new ImageUpscaler(model);

            var data = await File.ReadAllBytesAsync(filePath);
            var (inputWidth, inputHeight) = ImageUtils.GetImageDimensions(data);

            // A model rejects a knob it does not expose rather than ignoring it, so only send what
            // this one accepts
            var result = await imageUpscaler.UpscaleImageAsync(new ImageUpscalerConfig
            {
                InputImage = new InputImage { Data = data, MimeType = mimeType },
                ScaleFactor = capabilities.SupportsScaleFactor ? _imageUpscalerScaleFactor.Value : 0,
                Creativity = capabilities.SupportsCreativity ? _imageUpscalerCreativity.Value : 0,
            });

            var upscaledData = await result.Image.GetDataAsync();
            var marking = ImageProvenance.GetMarkingSupport(upscaledData);

            _imageUpscalerResult.Value =
                $"Upscaled image {inputWidth}x{inputHeight} to {result.Image.Width}x{result.Image.Height} ({result.Image.MimeType}, provenance {marking})";
            _imageUpscalerImageDataUrl.Value = $"data:{result.Image.MimeType};base64,{Convert.ToBase64String(upscaledData)}";
            _imageUpscalerStatus.Value = CheckUpscaledImage(inputWidth, inputHeight, result.Image, upscaledData);
        }
        catch (Exception ex)
        {
            _imageUpscalerError.Value = ex.Message;
            _imageUpscalerStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderDepthEstimatorCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], props: TestId("ai-depth-card"), content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Depth Estimator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _depthEstimatorModel.Value,
                        options: GetModelOptions<DepthEstimatorModel>(),
                        onValueChange: async v => _depthEstimatorModel.Value = v ?? _depthEstimatorModel.Value);
                });

                view.FileUpload(
                    [FileUpload.Zone.Base],
                    accept: ["image/*"],
                    multiple: false,
                    onUploadComplete: async args =>
                    {
                        if (args.LocalTempFilePath is not { } path)
                        {
                            return;
                        }

                        lock (_uploadedInputLock)
                        {
                            _depthEstimatorFile = new UploadedFile(path, args.FileName, args.MimeType);
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                            _depthEstimatorFileName.Value = args.FileName;
#pragma warning restore IKON019
                        }
                    },
                    content: view =>
                    {
                        view.Column([Layout.Column.Center], content: view =>
                        {
                            view.Icon([Media.PlaceholderIcon], name: "image");
                            view.Text([Text.Body], string.IsNullOrEmpty(_depthEstimatorFileName.Value) ? "Upload image" : _depthEstimatorFileName.Value);
                        });
                    });

                view.Row([Layout.Row.Md, "mt-4 items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Estimate from Upload",
                        disabled: _depthEstimatorProcessing.Value || _depthEstimatorFile == null,
                        onClick: EstimateDepthAsync);

                    view.Button(
                        [Button.PrimaryMd],
                        text: "Estimate from Sample Image",
                        props: TestId("ai-depth-sample"),
                        disabled: _depthEstimatorProcessing.Value,
                        onClick: EstimateSampleDepthAsync);

                    if (_depthEstimatorProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_depthEstimatorError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-depth-error"), content: view =>
                    {
                        view.Text([Alert.Description], _depthEstimatorError.Value);
                    });
                }

                if (!string.IsNullOrEmpty(_depthEstimatorResult.Value))
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-depth-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Result");
                        view.Text([Alert.Description], _depthEstimatorResult.Value);
                    });
                }

                RenderAIStatus(view, _depthEstimatorStatus, "ai-depth-status");

                if (!string.IsNullOrEmpty(_depthEstimatorImageDataUrl.Value))
                {
                    view.Image(["mt-4 self-start max-w-full h-auto max-h-[400px] rounded-lg border border-secondary"],
                        src: _depthEstimatorImageDataUrl.Value,
                        alt: "Depth map");
                }
            });
        });
    }

    private async Task EstimateDepthAsync()
    {
        if (_depthEstimatorFile is not { } file || !File.Exists(file.Path))
        {
            _depthEstimatorError.Value = "File not found";
            return;
        }

        await EstimateDepthCoreAsync(file.Path, file.MimeType);
    }

    private async Task EstimateSampleDepthAsync()
        => await EstimateDepthCoreAsync(Path.Combine(app.PrivateDirectory, "santa.jpg"), MimeTypes.ImageJpeg);

    private async Task EstimateDepthCoreAsync(string filePath, string mimeType)
    {
        using var _ = _depthEstimatorProcessing.AsToken();
        _depthEstimatorError.Value = null;
        _depthEstimatorResult.Value = null;
        _depthEstimatorImageDataUrl.Value = null;
        _depthEstimatorStatus.Value = null;

        try
        {
            var model = Enum.Parse<DepthEstimatorModel>(_depthEstimatorModel.Value);
            using var estimator = new DepthEstimator(model);

            var data = await File.ReadAllBytesAsync(filePath);
            var result = await estimator.EstimateDepthAsync(new DepthEstimatorConfig
            {
                InputImage = new InputImage { Data = data, MimeType = mimeType }
            });

            var depthData = await result.Depth.GetDataAsync();
            _depthEstimatorResult.Value = $"Depth map {result.Depth.Width}x{result.Depth.Height} ({result.Depth.MimeType})";
            _depthEstimatorImageDataUrl.Value = $"data:{result.Depth.MimeType};base64,{Convert.ToBase64String(depthData)}";
            _depthEstimatorStatus.Value = CheckDepthMap(result.Depth, depthData);
        }
        catch (Exception ex)
        {
            _depthEstimatorError.Value = ex.Message;
            _depthEstimatorStatus.Value = FailStatus(ex.Message);
        }
    }

    private void RenderMeshGeneratorCard(UIView view)
    {
        view.Box([Card.Default, "p-6 mb-6"], props: TestId("ai-mesh-card"), content: view =>
        {
            view.Text([Text.H3, "mb-2"], "Mesh Generator");

            view.Column([Layout.Column.Md], content: view =>
            {
                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Model");
                    view.Select(
                        ariaLabel: "Model",
                        value: _meshGeneratorModel.Value,
                        options: GetModelOptions<MeshGeneratorModel>(),
                        onValueChange: async v => _meshGeneratorModel.Value = v ?? _meshGeneratorModel.Value);
                });

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Prompt");
                    view.TextArea(
                        [Textarea.Default],
                        ariaLabel: "Prompt",
                        value: _meshGeneratorPrompt.Value,
                        onValueChange: async v => _meshGeneratorPrompt.Value = v ?? "");
                });

                view.Row([Layout.Row.InlineCenter, "flex-wrap"], content: view =>
                {
                    view.Checkbox(
                        [Checkbox.Default],
                        value: _meshGeneratorTexture.Value,
                        onValueChange: async v => _meshGeneratorTexture.Value = v,
                        label: "Texture");
                });

                RenderMeshGeneratorOptions(view);

                view.Box([FormField.Root], content: view =>
                {
                    view.Text([FormField.Label], "Input Image (optional, image-to-mesh)");

                    view.FileUpload(
                        [FileUpload.Zone.Base],
                        accept: ["image/*"],
                        multiple: false,
                        onUploadComplete: async args =>
                        {
                            if (args.LocalTempFilePath == null)
                            {
                                return;
                            }

                            var input = new UploadedInput(await File.ReadAllBytesAsync(args.LocalTempFilePath), args.MimeType);

                            lock (_uploadedInputLock)
                            {
                                _meshGeneratorInputImage = input;
#pragma warning disable IKON019 // names the file in this card's one shared upload slot, which its run button reads
                                _meshGeneratorInputImageName.Value = args.FileName;
#pragma warning restore IKON019
                            }
                        },
                        content: view =>
                        {
                            view.Column([Layout.Column.Center], content: view =>
                            {
                                view.Icon([Media.PlaceholderIcon], name: "image");
                                view.Text([Text.Body], "Upload input image");
                            });
                        });

                    if (!string.IsNullOrEmpty(_meshGeneratorInputImageName.Value))
                    {
                        view.Row([Layout.Row.InlineCenter, "mt-2 flex-wrap"], content: view =>
                        {
                            view.Text([Text.Caption], _meshGeneratorInputImageName.Value);
                            view.Button(
                                [Button.OutlineMd, Button.Icon],
                                ariaLabel: "Clear input image",
                                onClick: async () =>
                                {
                                    lock (_uploadedInputLock)
                                    {
                                        _meshGeneratorInputImage = null;
                                        _meshGeneratorInputImageName.Value = "";
                                    }
                                },
                                content: v => v.Icon([Icon.Default], name: "x"));
                        });
                    }
                });

                view.Row([Layout.Row.Md, "items-center flex-wrap"], content: view =>
                {
                    view.Button(
                        [Button.PrimaryMd],
                        text: "Generate Mesh",
                        props: TestId("ai-mesh-run"),
                        disabled: _meshGeneratorProcessing.Value
                            || (string.IsNullOrWhiteSpace(_meshGeneratorPrompt.Value) && _meshGeneratorInputImage == null),
                        onClick: GenerateMeshAsync);

                    if (_meshGeneratorProcessing.Value)
                    {
                        view.Box([Icon.Spinner]);
                    }
                });

                if (!string.IsNullOrEmpty(_meshGeneratorError.Value))
                {
                    view.Box([Alert.Error, "mt-4"], props: TestId("ai-mesh-error"), content: view =>
                    {
                        view.Text([Alert.Description], _meshGeneratorError.Value);
                    });
                }

                var mesh = _meshGeneratorResultData;

                if (!string.IsNullOrEmpty(_meshGeneratorResult.Value) && mesh != null)
                {
                    view.Box([Alert.Success, "mt-4"], props: TestId("ai-mesh-result"), content: view =>
                    {
                        view.Text([Alert.Title], "Result");
                        view.Text([Alert.Description], _meshGeneratorResult.Value);
                    });

                    if (_meshThumbnailLink is { } thumbnailLink)
                    {
                        view.Image(["mt-4 self-start max-w-full h-auto max-h-[300px] rounded-lg border border-secondary"],
                            src: thumbnailLink,
                            alt: "Mesh thumbnail");
                    }

                    view.Row([Layout.Row.Md, "mt-4 items-center flex-wrap"], content: view =>
                    {
                        foreach (var (label, url) in _meshGeneratorLinks)
                        {
                            RenderMeshDownloadButton(view, label, url);
                        }
                    });

                    RenderMeshOperations(view, mesh);
                }

                RenderAIStatus(view, _meshGeneratorStatus, "ai-mesh-status");
            });
        });
    }

    // A result file's link lasts about an hour, so it is fetched once when the result arrives rather than on each render
    private static async Task<IReadOnlyList<(string Label, string Url)>> MeshFileLinksAsync(IEnumerable<MeshGeneratorFile> files)
    {
        var links = new List<(string, string)>();

        foreach (var file in files)
        {
            links.Add((file.Name, await file.GetLinkAsync()));
        }

        return links;
    }

    private static void RenderMeshDownloadButton(UIView view, string label, string? url)
    {
        if (string.IsNullOrEmpty(url))
        {
            return;
        }

        view.Button([Button.PrimaryMd],
            href: url,
            target: "_blank",
            content: v =>
            {
                v.Icon([Icon.Default, "mr-2"], name: "download");
                v.Text(text: label);
            });
    }

    private async Task GenerateMeshAsync()
    {
        using var _ = _meshGeneratorProcessing.AsToken();
        _meshGeneratorError.Value = null;
        _meshGeneratorResult.Value = null;
        _meshGeneratorResultData = null;
        _meshGeneratorLinks = [];
        _meshThumbnailLink = null;
        _meshGeneratorStatus.Value = null;

        try
        {
            var model = Enum.Parse<MeshGeneratorModel>(_meshGeneratorModel.Value);
            using var generator = new MeshGenerator(model);

            var config = new MeshGeneratorConfig
            {
                Prompt = _meshGeneratorPrompt.Value,
                Texture = _meshGeneratorTexture.Value
            };

            if (_meshGeneratorInputImage is { } inputImage)
            {
                config.InputImages.Add(new InputImage
                {
                    Data = inputImage.Data,
                    MimeType = inputImage.MimeType
                });
            }

            config = ApplyMeshGeneratorOptions(config);

            var result = await generator.GenerateMeshAsync(config);

            _meshGeneratorLinks = await MeshFileLinksAsync(result.Files);
            _meshThumbnailLink = result.Thumbnail is { } thumbnail ? await thumbnail.GetLinkAsync() : null;
            _meshGeneratorResultData = result;
            _meshRigTaskId.Value = null;
            _meshOpsResult.Value = null;
            _meshOpsError.Value = null;
            var files = result.Files.Count > 0 ? $", {result.Files.Count} file(s)" : "";
            _meshGeneratorResult.Value = result.Glb?.ExpiresAt is { } expiresAt
                ? $"Mesh generated (files deleted at {expiresAt:u}{files})"
                : $"Mesh generated (provider links{files})";
            _meshGeneratorStatus.Value = await CheckGeneratedMeshAsync(result);
        }
        catch (Exception ex)
        {
            _meshGeneratorError.Value = ex.Message;
            _meshGeneratorStatus.Value = FailStatus(ex.Message);
        }
    }
}
