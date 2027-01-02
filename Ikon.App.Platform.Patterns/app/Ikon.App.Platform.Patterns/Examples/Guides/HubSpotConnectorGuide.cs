using Ikon.Connectors;
using Ikon.Connectors.HubSpot;

namespace Ikon.App.Platform.Patterns.Examples;

file sealed class HubSpotConnectorGuideExamples
{
    private readonly string _clientSecret = "";

    private static Task SaveRefreshTokenAsync(long? hubId, string refreshToken, CancellationToken ct = default) => Task.CompletedTask;

    private static Task HandleEventsAsync(string body) => Task.CompletedTask;

    public void HubSpotStaticToken(string serviceKey)
    {
        #region example:connectors-hubspot-token
        var tokens = HubSpotTokenProvider.ForToken(serviceKey);
        #endregion

        Log.Instance.Debug($"{tokens}");
    }

    public async Task HubSpotInstallAsync(string clientId, string clientSecret, string redirectUri, string state, string code)
    {
        #region example:connectors-hubspot-install
        var installUrl = HubSpotAuth.AuthorizeUrl(clientId, ["oauth", "crm.objects.contacts.read", "crm.objects.contacts.write"], redirectUri, state);

        // ... a HubSpot user installs the app; the redirect back carries `code`:
        var installed = await HubSpotAuth.ExchangeCodeAsync(clientId, clientSecret, code, redirectUri);
        await SaveRefreshTokenAsync(installed.HubId, installed.RefreshToken!);
        #endregion

        Log.Instance.Debug($"{installUrl}");
    }

    public void HubSpotRefreshing(string clientId, string clientSecret, string refreshToken, long hubId)
    {
        #region example:connectors-hubspot-refresh
        var tokens = new HubSpotTokenProvider(new HubSpotCredentials(clientId, clientSecret, refreshToken),
            onRefreshTokenRotated: (rotated, ct) => SaveRefreshTokenAsync(hubId, rotated, ct));
        #endregion

        Log.Instance.Debug($"{tokens}");
    }

    public async Task HubSpotContactsAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-contacts
        var contacts = new HubSpotContacts(tokens);

        var ann = await contacts.FindContactByEmailAsync("ann@example.com")
            ?? await contacts.CreateContactAsync(new NewHubSpotContact { Email = "ann@example.com", FirstName = "Ann", LifecycleStage = "lead" });

        await contacts.UpdateContactAsync(ann.Id, jobTitle: "CTO", properties: new Dictionary<string, string?> { ["lead_score"] = "80" });
        #endregion
    }

    public async Task HubSpotSearchAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-search
        var deals = new HubSpotDeals(tokens);
        var query = HubSpotSearchQuery.Where(
                new HubSpotFilter("dealstage", HubSpotFilterOperator.In) { Values = ["appointmentscheduled", "qualifiedtobuy"] },
                new HubSpotFilter("amount", HubSpotFilterOperator.GreaterThanOrEqual, "10000"))
            with { SortBy = "closedate" };

        string? cursor = null;

        do
        {
            var page = await deals.SearchDealsAsync(query, limit: 100, cursor: cursor);

            foreach (var deal in page.Items)
            {
                Log.Instance.Info($"{deal.Name}: {deal.Amount} closes {deal.CloseDate:d}");
            }

            cursor = page.NextCursor;
        }
        while (cursor is not null);
        #endregion
    }

    public async Task HubSpotRecordsAsync(HubSpotTokenProvider tokens, IReadOnlyList<(string Email, string Name)> people)
    {
        #region example:connectors-hubspot-records
        var crm = new HubSpotObjects(tokens);

        var updates = people
            .Select(person => new HubSpotRecordUpdate(person.Email, new Dictionary<string, string?> { ["firstname"] = person.Name }))
            .ToList();
        await crm.UpsertRecordsAsync(HubSpotObjectType.Contacts, "email", updates);

        var order = await crm.GetRecordAsync("2-3456789", "1001", new HubSpotReadOptions { Properties = ["order_total"], Associations = ["contacts"] });
        Log.Instance.Info($"Order {order.Id}: {order["order_total"]} for {string.Join(", ", order.Associations.GetValueOrDefault("contacts", []))}");
        #endregion
    }

    public async Task HubSpotBulkCreateAsync(HubSpotTokenProvider tokens, IReadOnlyList<string> emails)
    {
        #region example:connectors-hubspot-bulk-create
        var records = emails.Select(email => new NewHubSpotRecord(new Dictionary<string, string?> { ["email"] = email })).ToList();
        var result = await new HubSpotObjects(tokens).CreateRecordsAsync(HubSpotObjectType.Contacts, records);

        foreach (var failure in result.Failed)
        {
            var refused = failure.Inputs.Select(index => emails[index]);
            Log.Instance.Warning($"HubSpot refused {string.Join(", ", refused)}: {failure.ErrorCode} {failure.Reason}");
        }
        #endregion
    }

    public async Task HubSpotAssociationsAsync(HubSpotTokenProvider tokens, string contactId, string companyId, IReadOnlyList<string> dealIds)
    {
        #region example:connectors-hubspot-associations
        var schema = new HubSpotAssociationSchema(tokens);
        var labels = await schema.ListLabelsAsync(HubSpotObjectType.Contacts, HubSpotObjectType.Companies);
        var billing = labels.First(label => label.Label == "Billing contact");

        var associations = new HubSpotAssociations(tokens);
        await associations.SetAssociationLabelsAsync(HubSpotObjectType.Contacts, contactId, HubSpotObjectType.Companies, companyId,
            [new HubSpotAssociationType(billing.TypeId, billing.Category)]);

        var contactsByDeal = await associations.GetAssociationsAsync(HubSpotObjectType.Deals, HubSpotObjectType.Contacts, dealIds);

        foreach (var (dealId, contacts) in contactsByDeal)
        {
            Log.Instance.Info($"Deal {dealId} has {contacts.Count} contacts");
        }
        #endregion
    }

    public async Task HubSpotPropertiesAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-properties
        var properties = new HubSpotProperties(tokens);

        if (await properties.FindPropertyAsync(HubSpotObjectType.Contacts, "customer_tier") is null)
        {
            await properties.CreatePropertyAsync(HubSpotObjectType.Contacts,
                new HubSpotPropertySpec("customer_tier", "Customer tier", HubSpotPropertyType.Enumeration, HubSpotFieldType.Select, "contactinformation")
                {
                    Options = [new HubSpotPropertyOption("Gold", "gold"), new HubSpotPropertyOption("Silver", "silver", DisplayOrder: 1)],
                });
        }

        await properties.SetValidationRuleAsync("0-1", "customer_code", "REGEX", ["^[A-Z]{3}[0-9]{4}$", "Three letters and four digits"]);
        #endregion
    }

    public async Task HubSpotPipelinesAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-pipelines
        var pipelines = new HubSpotPipelines(tokens);

        var renewals = await pipelines.CreatePipelineAsync(HubSpotObjectType.Deals, new HubSpotPipelineSpec("Renewals", 1,
        [
            HubSpotStageSpec.Deal("Due", 0, 0.5m),
            HubSpotStageSpec.Deal("Renewed", 1, 1m),
            HubSpotStageSpec.Deal("Lapsed", 2, 0m),
        ]));

        foreach (var stage in renewals.Stages)
        {
            Log.Instance.Info($"{stage.Label} ({stage.Id}): {stage.Probability:P0}");
        }
        #endregion
    }

    public async Task HubSpotCustomObjectsAsync(HubSpotTokenProvider tokens, string carsTypeId, string ownerEmail)
    {
        #region example:connectors-hubspot-custom-objects
        var schemas = new HubSpotSchemas(tokens);
        var cars = await schemas.FindSchemaAsync(carsTypeId) ?? await schemas.CreateSchemaAsync(new HubSpotObjectSchemaSpec("cars", "Car", "Cars", "plate",
        [
            new HubSpotPropertySpec("plate", "Plate", HubSpotPropertyType.String, HubSpotFieldType.Text, "cars_information"),
        ])
        {
            RequiredProperties = ["plate"],
            AssociatedObjects = ["CONTACT"],
        });

        var owner = await new HubSpotOwners(tokens).FindOwnerByEmailAsync(ownerEmail);
        await new HubSpotObjects(tokens).CreateRecordAsync(cars.ObjectTypeId, new Dictionary<string, string?>
        {
            ["plate"] = "ABC-123",
            ["hubspot_owner_id"] = owner?.Id,
        });
        #endregion
    }

    public async Task HubSpotListsAsync(HubSpotTokenProvider tokens, IReadOnlyList<string> attendeeContactIds)
    {
        #region example:connectors-hubspot-lists
        var lists = new HubSpotLists(tokens);
        var webinar = await lists.FindListByNameAsync("0-1", "Webinar attendees")
            ?? await lists.CreateListAsync(new HubSpotListSpec("Webinar attendees", "0-1", HubSpotListProcessingType.Manual));

        var change = await new HubSpotListMemberships(tokens).AddMembersAsync(webinar.ListId, attendeeContactIds);

        if (change.Missing.Count > 0)
        {
            Log.Instance.Warning($"{change.Missing.Count} attendees are not HubSpot contacts");
        }
        #endregion
    }

    public async Task<string> HubSpotStartImportAsync(HubSpotTokenProvider tokens, Stream csv, long size)
    {
        #region example:connectors-hubspot-import
        var import = await new HubSpotImports(tokens).StartImportAsync(new HubSpotImportSpec("Trade fair leads", "leads.csv",
            new Dictionary<string, string> { ["0-1"] = "UPSERT" },
            [
                new HubSpotImportColumn("Email", "0-1", "email", "HUBSPOT_ALTERNATE_ID"),
                new HubSpotImportColumn("First name", "0-1", "firstname"),
            ]), csv, size);
        #endregion
        return import.Id;
    }

    public async Task HubSpotCheckExportAsync(HubSpotTokenProvider tokens, string exportId)
    {
        #region example:connectors-hubspot-export
        var exports = new HubSpotExports(tokens);
        var export = await exports.GetExportAsync(exportId);

        if (export.Complete)
        {
            var file = await exports.DownloadExportBytesAsync(exportId, maxBytes: 50_000_000);
            Log.Instance.Info($"Export {exportId}: {file.Length} bytes");
        }
        #endregion
    }

    public async Task<decimal> HubSpotLineItemsAsync(HubSpotTokenProvider tokens, string dealId)
    {
        #region example:connectors-hubspot-line-items
        var products = new HubSpotProducts(tokens);
        var seat = await products.CreateProductAsync(new NewHubSpotProduct("Seat licence") { Price = 40m, RecurringBillingPeriod = "P12M" });

        var lineItems = new HubSpotLineItems(tokens);
        await lineItems.AddProductToDealAsync(dealId, seat.Id, quantity: 25);
        var lines = await lineItems.ListLineItemsOfAsync(HubSpotObjectType.Deals, dealId);
        var total = lines.Sum(line => line.Amount ?? 0);
        #endregion
        return total;
    }

    public async Task<HubSpotQuote> HubSpotQuotesAsync(HubSpotTokenProvider tokens, string dealId, string contactId, IReadOnlyList<string> lineItemIds)
    {
        #region example:connectors-hubspot-quotes
        var quotes = new HubSpotQuotes(tokens);
        var template = (await quotes.ListQuoteTemplatesAsync())[0];
        var quote = await quotes.CreateQuoteAsync(new NewHubSpotQuote("Seats for 2027", DateTimeOffset.UtcNow.AddDays(30), template.Id)
        {
            DealId = dealId,
            ContactIds = [contactId],
            LineItemIds = lineItemIds,
        });
        #endregion
        return quote;
    }

    public async Task<HubSpotPriceBookValidation> HubSpotPriceBooksAsync(HubSpotTokenProvider tokens, string bookId, string itemId)
    {
        #region example:connectors-hubspot-price-books
        var books = new HubSpotPriceBooks(tokens);
        await books.DeactivatePriceBookAsync(bookId);
        await books.SetPricesAsync(bookId, itemId, [new HubSpotPrice("EUR", 600m), new HubSpotPrice("USD", 650m)]);
        var validation = await books.ValidatePriceBookAsync(bookId);
        if (validation.IsValid)
        {
            await books.ActivatePriceBookAsync(bookId);
        }
        #endregion
        return validation;
    }

    public async Task HubSpotCallingAsync(long appId, string developerKey)
    {
        #region example:connectors-hubspot-calling
        var app = new HubSpotDeveloperApp(appId, developerKey);
        var calling = new HubSpotCallingExtension(app);
        await calling.CreateSettingsAsync(new NewHubSpotCallingSettings("Dialer", "https://dialer.example.com/widget", 400, 600)
        {
            IsReady = true,
            SupportsInboundCalling = true,
        });
        await calling.SetRecordingUrlAsync("https://dialer.example.com/recordings/%s");
        #endregion
    }

    public async Task HubSpotTaskSeriesAsync(HubSpotTokenProvider tokens, string dealId)
    {
        #region example:connectors-hubspot-task-series
        var activities = new HubSpotActivities(tokens);
        var review = await activities.CreateTaskAsync("Weekly pipeline review", DateTimeOffset.UtcNow.AddDays(1), [HubSpotRecordRef.Deal(dealId)]);
        await activities.RepeatTaskAsync(review.Id, "FREQ=WEEKLY", DateTimeOffset.UtcNow.AddDays(1));
        #endregion
    }

    public async Task HubSpotActivitiesAsync(HubSpotTokenProvider tokens, string contactId, string dealId)
    {
        #region example:connectors-hubspot-activities
        var activities = new HubSpotActivities(tokens);

        await activities.CreateNoteAsync("Asked for a quote for 40 seats.",
            [HubSpotRecordRef.Contact(contactId), HubSpotRecordRef.Deal(dealId)]);

        await activities.CreateTaskAsync(new NewHubSpotTask("Send the quote")
        {
            Due = DateTimeOffset.UtcNow.AddDays(2),
            Priority = "HIGH",
            AssociateWith = [HubSpotRecordRef.Deal(dealId)],
        });
        #endregion
    }

    public async Task HubSpotMarketingEmailsAsync(HubSpotTokenProvider tokens, string campaignId)
    {
        #region example:connectors-hubspot-marketing-emails
        var emails = new HubSpotMarketingEmails(tokens);
        var drafts = await emails.ListEmailsAsync(new HubSpotMarketingEmailQuery(CampaignId: campaignId, IsPublished: false));
        var launch = drafts.FirstOrDefault(email => email.Name == "Launch")
            ?? await emails.CreateEmailAsync(new NewHubSpotMarketingEmail("Launch") { Subject = "We are live", CampaignId = campaignId });
        #endregion

        Log.Instance.Debug($"{launch.Id}");
    }

    public async Task HubSpotCampaignsAsync(HubSpotTokenProvider tokens, string formId)
    {
        #region example:connectors-hubspot-campaigns
        var campaigns = new HubSpotCampaigns(tokens);
        var spring = await campaigns.CreateCampaignAsync(new NewHubSpotCampaign("Spring launch")
        {
            StartDate = "2027-03-01",
            EndDate = "2027-04-30",
            Status = HubSpotCampaignStatus.Planned,
        });
        await campaigns.AddCampaignAssetAsync(spring.Id, HubSpotCampaignAssetType.Form, formId);
        #endregion
    }

    public async Task HubSpotMarketingEventsAsync(HubSpotTokenProvider tokens, string contactId)
    {
        #region example:connectors-hubspot-marketing-events
        var events = new HubSpotMarketingEvents(tokens);
        var webinar = await events.CreateEventAsync(new NewHubSpotMarketingEvent("Product tour", "tour-2027-03", "acme", "Acme")
        {
            Type = "WEBINAR",
            StartsAt = new DateTimeOffset(2027, 3, 1, 15, 0, 0, TimeSpan.Zero),
        });
        await events.RecordAttendanceAsync(webinar.ObjectId, HubSpotEventAttendance.Registered, [contactId], DateTimeOffset.UtcNow);
        #endregion
    }

    public async Task HubSpotSmtpTokenAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-smtp-token
        var transactional = new HubSpotTransactionalEmail(tokens);
        var created = await transactional.CreateSmtpTokenAsync("Receipts");
        await SaveSmtpSecretAsync(created.Token.Id, created.Password);
        #endregion
    }

    private static Task SaveSmtpSecretAsync(string userName, string password) => Task.CompletedTask;

    public async Task HubSpotFormsAsync(string portalId, string formGuid, string email, string firstName, string? hutk)
    {
        #region example:connectors-hubspot-forms
        var forms = new HubSpotForms();
        var result = await forms.SubmitFormAsync(portalId, formGuid,
            [new HubSpotFormField("0-1", "email", email), new HubSpotFormField("0-1", "firstname", firstName)],
            new HubSpotFormContext(Hutk: hutk, PageUri: "https://example.com/signup"));
        #endregion

        Log.Instance.Debug($"{result.InlineMessage}");
    }

    public async Task HubSpotSubscriptionsAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-subscriptions
        var preferences = new HubSpotCommunicationPreferences(tokens);
        var newsletter = (await preferences.ListDefinitionsAsync()).First(type => type.Name == "Newsletter");
        await preferences.SetStatusAsync("ann@example.com", long.Parse(newsletter.Id), HubSpotSubscriptionState.Unsubscribed,
            legalBasis: "LEGITIMATE_INTEREST_OTHER", legalBasisExplanation: "Asked to stop in a support chat");
        #endregion
    }

    public async Task HubSpotCustomEventsAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-custom-events
        var customEvents = new HubSpotCustomEvents(tokens);
        var signedUp = await customEvents.FindEventDefinitionAsync("signed_up")
            ?? await customEvents.CreateEventDefinitionAsync(new HubSpotEventDefinitionSpec("Signed up")
            {
                Name = "signed_up",
                Properties = [new HubSpotEventPropertySpec("Plan", "string")],
            });
        await customEvents.SendEventAsync(new NewHubSpotEventOccurrence(signedUp.FullyQualifiedName!)
        {
            Email = "ann@example.com",
            Properties = new Dictionary<string, string?> { ["plan"] = "pro" },
        });
        #endregion
    }

    public async Task HubSpotBlogPostsAsync(HubSpotTokenProvider tokens, string blogId, string authorId)
    {
        #region example:connectors-hubspot-blog-posts
        var posts = new HubSpotBlogPosts(tokens);
        var post = await posts.CreateBlogPostAsync(new NewHubSpotBlogPost("Spring release", blogId)
        {
            Slug = "spring-release",
            BlogAuthorId = authorId,
            MetaDescription = "What is new this spring",
            UseFeaturedImage = false,
            PostBody = "<p>Here is what changed.</p>",
        });
        var drafts = await posts.ListBlogPostsAsync(new HubSpotContentQuery { Sort = "-updatedAt" }, HubSpotContentState.Draft);
        #endregion

        Log.Instance.Debug($"{post.Id} {drafts.Count}");
    }

    public async Task HubSpotBlogsAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-blogs
        var blogs = new HubSpotBlogs(tokens);
        var news = (await blogs.ListBlogsAsync()).First(blog => blog.Name == "News");
        var filters = new Dictionary<string, string> { ["fullName__icontains"] = "Lee" };
        var author = (await blogs.ListBlogAuthorsAsync(filters)).FirstOrDefault()
            ?? await blogs.CreateBlogAuthorAsync(new NewHubSpotBlogAuthor("Ann Lee") { Slug = "ann-lee" });
        #endregion

        Log.Instance.Debug($"{news.Id} {author.Id}");
    }

    public async Task HubSpotPagesAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-pages
        var pages = new HubSpotPages(tokens);
        var about = await pages.CreateSitePageAsync(new NewHubSpotSitePage("About us", "templates/page.html")
        {
            Slug = "about",
            State = HubSpotContentState.Draft,
        });
        await pages.ScheduleSitePageAsync(about.Id, new DateTimeOffset(2027, 3, 1, 8, 0, 0, TimeSpan.Zero));
        var finnish = await pages.CreateSitePageLanguageVariationAsync(about.Id, "fi");
        #endregion

        Log.Instance.Debug($"{finnish.Id}");
    }

    public async Task HubSpotHubDbAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-hubdb
        var hubDb = new HubSpotHubDb(tokens);
        var open = await hubDb.ListRowsAsync("stores",
            [new HubSpotHubDbRowFilter("city", HubSpotHubDbOperator.In, "Helsinki,Espoo")], sort: "name");
        await hubDb.CreateRowAsync("stores", new NewHubSpotHubDbRow(new Dictionary<string, object?>
        {
            ["city"] = "Turku",
            ["size"] = 3,
        }) { Path = "turku" });
        #endregion

        Log.Instance.Debug($"{open.Count}");
    }

    public async Task HubSpotRedirectsAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-redirects
        var redirects = new HubSpotUrlRedirects(tokens);
        await redirects.CreateUrlRedirectAsync(
            new NewHubSpotUrlRedirect("/pricing-2026", "/pricing", HubSpotRedirectStyle.Permanent));
        var domains = await new HubSpotDomains(tokens).ListDomainsAsync();
        var blogDomain = domains.FirstOrDefault(domain => domain.IsUsedForBlogPost);
        #endregion

        Log.Instance.Debug($"{blogDomain?.Domain}");
    }

    public async Task HubSpotSourceCodeAsync(HubSpotTokenProvider tokens, Stream template, long size)
    {
        #region example:connectors-hubspot-source-code
        var sourceCode = new HubSpotSourceCode(tokens);
        var path = "my-theme/templates/home.html";
        await sourceCode.UploadFileAsync(HubSpotSourceEnvironment.Draft, path, template, size);
        var live = await sourceCode.DownloadFileBytesAsync(HubSpotSourceEnvironment.Published, path, 1_000_000);
        #endregion

        Log.Instance.Debug($"{live.Length}");
    }

    public async Task HubSpotSiteSearchAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-site-search
        var search = new HubSpotSiteSearch(tokens);
        var found = await search.SearchAsync(new HubSpotSiteSearchQuery("pricing") { Types = [HubSpotSiteSearchType.BlogPost] });
        var audit = new HubSpotContentAudit(tokens);
        var deleted = await audit.ListAuditEventsPageAsync(new HubSpotContentAuditQuery(EventTypes: [HubSpotAuditEventType.Deleted]));
        #endregion

        Log.Instance.Debug($"{found.Total} {deleted.Items.Count}");
    }

    public async Task HubSpotMediaBridgeAsync(HubSpotTokenProvider tokens, string videoObjectTypeId, string sessionId, string hutk)
    {
        #region example:connectors-hubspot-media-bridge
        var objects = new HubSpotObjects(tokens);
        var video = await objects.CreateRecordAsync(videoObjectTypeId, new Dictionary<string, string?>
        {
            ["hs_title"] = "Product tour",
            ["hs_oembed_url"] = "https://video.example.com/oembed?id=tour",
        });
        var mediaBridge = new HubSpotMediaBridge(tokens);
        await mediaBridge.SendMediaPlayedAsync(new HubSpotMediaEvent(sessionId, DateTimeOffset.UtcNow)
        {
            MediaBridgeObjectId = video.Id,
            ContactUtk = hutk,
            PageName = "Product tour",
            PageUrl = "https://example.com/tour",
            MediaType = HubSpotMediaType.Video,
        });
        #endregion
    }

    public async Task HubSpotConversationsAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-conversations
        var conversations = new HubSpotConversations(tokens);
        var query = new HubSpotThreadQuery(Status: HubSpotThreadStatus.Open);
        foreach (var thread in await conversations.ListThreadsAsync(query))
        {
            var messages = await conversations.ListMessagesAsync(thread.Id);
            var last = messages.LastOrDefault(message => message.Type == "MESSAGE");

            if (last?.Direction == "INCOMING")
            {
                await conversations.AddCommentAsync(thread.Id, "Waiting for a reply");
            }
        }
        #endregion
    }

    public async Task HubSpotCustomChannelsAsync(
        HubSpotTokenProvider tokens, string channelId, string channelAccountId, string from, string to, string text, DateTimeOffset receivedAt)
    {
        #region example:connectors-hubspot-custom-channels
        var channels = new HubSpotCustomChannels(tokens);
        var phone = HubSpotDeliveryIdentifierType.PhoneNumber;
        var customer = new HubSpotChannelParticipant(new HubSpotDeliveryIdentifier(phone, from));
        var account = new HubSpotChannelParticipant(new HubSpotDeliveryIdentifier(phone, to));
        var message = new NewHubSpotChannelMessage(
            channelAccountId, "INCOMING", [customer], [account], text, receivedAt);
        await channels.PublishMessageAsync(channelId, message);
        #endregion
    }

    public async Task HubSpotSequencesAsync(HubSpotTokenProvider tokens, string contactId, string userId)
    {
        #region example:connectors-hubspot-sequences
        var sequences = new HubSpotSequences(tokens);
        var followUp = (await sequences.ListSequencesAsync(name: "Follow up")).Single();
        var current = await sequences.FindContactEnrollmentAsync(contactId);

        if (current is null)
        {
            var enrollment = new NewHubSpotSequenceEnrollment(followUp.Id, contactId, "rep@example.com");
            await sequences.EnrollContactAsync(userId, enrollment);
        }
        #endregion
    }

    public async Task HubSpotFilesAsync(HubSpotTokenProvider tokens, Stream content, long size)
    {
        #region example:connectors-hubspot-files
        var files = new HubSpotFiles(tokens);
        var upload = new HubSpotFileUpload("price-list.pdf", HubSpotFileAccess.Private)
        {
            FolderPath = "/sales",
            ContentType = "application/pdf",
        };
        var file = await files.UploadFileAsync(upload, content, size);
        var link = await files.GetSignedUrlAsync(file.Id);
        #endregion

        Log.Instance.Debug($"{link.Url}");
    }

    public async Task HubSpotSchedulerAsync(HubSpotTokenProvider tokens, string userId, string callId)
    {
        #region example:connectors-hubspot-scheduler
        var scheduler = new HubSpotScheduler(tokens);
        var link = (await scheduler.ListMeetingLinksAsync(organizerUserId: userId)).First();
        var month = await scheduler.GetAvailabilityAsync(link.Slug!, "Europe/Helsinki");
        var halfHours = month.ByDuration.FirstOrDefault(d => d.Duration == TimeSpan.FromMinutes(30));
        var recap = await scheduler.GetConversationRecapAsync("0-48", callId);
        var summary = recap.Summary.Status == "SUCCEEDED" ? recap.Summary.Value : null;
        #endregion

        Log.Instance.Debug($"{halfHours?.Slots.Count} {summary}");
    }

    public async Task HubSpotAccountAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-account
        var account = new HubSpotAccount(tokens);
        var details = await account.GetDetailsAsync();
        var query = new HubSpotAuditLogQuery { OccurredAfter = DateTimeOffset.UtcNow.AddDays(-1) };
        var changes = await account.ListAuditLogPageAsync(query);
        var egress = await account.ListIPRangesAsync(directions: ["EGRESS"], services: ["API"]);
        #endregion

        Log.Instance.Debug($"{details.TimeZone} {changes.Items.Count} {egress.Count}");
    }

    public async Task HubSpotUsersAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-users
        var users = new HubSpotUsers(tokens);
        var roles = await users.ListRolesAsync();
        var salesRole = roles.First(role => role.Name == "Sales");
        var newUser = new NewHubSpotUser("ann@example.com", SendWelcomeEmail: true)
        {
            RoleId = salesRole.Id,
        };
        var ann = await users.CreateUserAsync(newUser);
        var teams = await new HubSpotTeams(tokens).ListTeamsAsync();
        await users.UpdateUserAsync(ann.Id, new HubSpotUserUpdate { PrimaryTeamId = teams[0].Id });
        #endregion
    }

    public async Task HubSpotCurrenciesAsync(HubSpotTokenProvider tokens)
    {
        #region example:connectors-hubspot-currencies
        var company = (await new HubSpotAccount(tokens).GetDetailsAsync()).CompanyCurrency;
        var currencies = new HubSpotCurrencies(tokens);
        await currencies.CreateExchangeRateAsync(new NewHubSpotExchangeRate("USD", 0.92m));
        var current = await currencies.ListCurrentExchangeRatesAsync();
        var taxRates = await new HubSpotTaxRates(tokens).ListTaxRatesAsync(active: true);
        #endregion

        Log.Instance.Debug($"{company} {current.Count} {taxRates.Count}");
    }

    public async Task HubSpotWebhookJournalAsync(string clientId, string clientSecret, string? storedOffset)
    {
        #region example:connectors-hubspot-webhook-journal
        var appTokens = new HubSpotTokenProvider(new HubSpotAppCredentials(clientId, clientSecret));
        var journal = new HubSpotWebhookJournal(appTokens);
        var entry = storedOffset is null
            ? await journal.FindEarliestEntryAsync()
            : await journal.FindNextEntryAsync(storedOffset);

        if (entry is not null)
        {
            var events = await journal.DownloadEntryBytesAsync(entry, maxBytes: 10_000_000);
            await HandleJournalEventsAsync(events);
            await SaveOffsetAsync(entry.Offset);
        }
        #endregion
    }

    public async Task HubSpotDataStudioAsync(HubSpotTokenProvider tokens, Stream content, long size)
    {
        #region example:connectors-hubspot-data-studio
        var dataStudio = new HubSpotDataStudio(tokens);
        var source = new NewHubSpotFileDataSource([
            new HubSpotDataSourceColumn("region", HubSpotDataSourceColumnType.String),
            new HubSpotDataSourceColumn("total", HubSpotDataSourceColumnType.Decimal),
        ]) { Name = "Orders" };
        var upload = await dataStudio.CreateFileDataSourceAsync(source, "orders.csv", content, size);
        #endregion

        Log.Instance.Debug($"{upload.PreviewLink}");
    }

    public async Task HubSpotDeltaAsync(HubSpotTokenProvider tokens, string? storedCursor)
    {
        #region example:connectors-hubspot-delta
        var contacts = new HubSpotContacts(tokens);
        var delta = await contacts.ContactsDeltaAsync(storedCursor);

        foreach (var change in delta.Items)
        {
            if (change.Deleted)
            {
                await RemoveLocalContactAsync(change.Id);
            }
            else
            {
                await SaveLocalContactAsync(change.Record);
            }
        }

        await SaveCursorAsync(delta.Cursor);
        #endregion
    }

    private static Task RemoveLocalContactAsync(string id) => Task.CompletedTask;

    private static Task SaveLocalContactAsync(HubSpotContact contact) => Task.CompletedTask;

    private static Task SaveCursorAsync(string cursor) => Task.CompletedTask;

    private static Task HandleJournalEventsAsync(byte[] events) => Task.CompletedTask;

    private static Task SaveOffsetAsync(string offset) => Task.CompletedTask;

    public void HubSpotParseEvents(string body)
    {
        #region example:connectors-hubspot-events
        foreach (var hubSpotEvent in HubSpotWebhooks.Parse(body))
        {
            if (hubSpotEvent.SubscriptionType == "contact.propertyChange")
            {
                Log.Instance.Info($"Contact {hubSpotEvent.ObjectId} {hubSpotEvent.PropertyName} = {hubSpotEvent.PropertyValue}");
            }
        }
        #endregion
    }

    #region example:connectors-hubspot-verify
    [HttpPost("/hubspot/events", Auth = EndpointAuth.Public)]
    public async Task<HttpResult> OnHubSpotEventsAsync(Ikon.App.HttpRequest request)
    {
        // HubSpot signs the URL it called, which request.Url holds as it was sent
        if (request.Url is not { } url || !HubSpotAuth.VerifyRequest(_clientSecret, "POST", url, request.Body, request.Headers))
        {
            return HttpResult.Unauthorized();
        }

        await HandleEventsAsync(request.Body);
        return HttpResult.Ok();
    }
    #endregion

    #region example:connectors-hubspot-workflow-actions
    [HttpPost("/hubspot/score", Auth = EndpointAuth.Public)]
    public HttpResult OnScoreLead(Ikon.App.HttpRequest request)
    {
        var verified = request.Url is { } url
            && HubSpotAuth.VerifyRequest(_clientSecret, "POST", url, request.Body, request.Headers);

        if (!verified || HubSpotActionRequest.Parse(request.Body) is not { } action)
        {
            return HttpResult.Unauthorized();
        }

        var weight = int.TryParse(action.InputFields.GetValueOrDefault("weight"), out var w) ? w : 1;
        var outputs = new Dictionary<string, object?> { ["score"] = weight * 10 };
        return HttpResult.Json(HubSpotActionResponse.Json(HubSpotExecutionState.Success, outputs));
    }
    #endregion
}
