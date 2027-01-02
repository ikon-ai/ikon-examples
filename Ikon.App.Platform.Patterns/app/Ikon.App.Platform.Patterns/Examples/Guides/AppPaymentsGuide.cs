namespace Ikon.App.Platform.Patterns.Examples;

// The payments guide, as one file that compiles.
file sealed class PaymentsGuideExamples(IApp<SessionIdentity, ClientParameters> app)
{
    private static Task OnPaymentAsync(PaymentEvent evt) => Task.CompletedTask;

    private static Task FulfilAsync(PaymentEvent evt) => Task.CompletedTask;

    private static Task ExtendAsync(PaymentEvent evt) => Task.CompletedTask;

    private static Task RevokeAsync(PaymentEvent evt) => Task.CompletedTask;

    private static Task OnRefundAsync(PaymentEvent evt) => Task.CompletedTask;

    private static Task BlockCustomerAsync(string customerKey) => Task.CompletedTask;

    private static Task UnblockCustomerAsync(string customerKey) => Task.CompletedTask;

    public async Task SetUpAsync()
    {
        #region example:payments-setup
        // 1. No provider setup needed — commands charge with the provider you enabled for the app.
        //    Pin a default ONLY if you enabled more than one and want to skip passing provider: each call:
        //    app.Payments.DefaultProvider = PaymentProvider.Stripe;   // optional; unset = the space's provider
        // Success/cancel redirects default to your app's own URL — the user returns to the app after paying.
        // Set DefaultSuccessUrl / DefaultCancelUrl only for a custom destination, e.g. app-URL + "/paid" and
        // "/cancel" routes where you render a confirmation (branch on the client's InitialPath in UI.Root —
        // strip the query first: InitialPath carries the deep link's query string, and payment providers
        // may append their own params to the return URL: var path = InitialPath.Split('?', 2)[0];).

        // 2. React to normalized events the backend pushes — no webhook to host.
        app.Payments.PaymentEventReceived += async evt =>
        {
            // evt.Type = PaymentPaid | PaymentRefunded | SubscriptionActivated | SubscriptionUpdated |
            //   SubscriptionRenewed | SubscriptionRenewalFailed | SubscriptionCanceled | … (null if unknown)
            // Deduped on evt.EventId; evt.Payload() is the normalized projection.
            await OnPaymentAsync(evt);
        };

        // 3. Take a payment, then redirect the user to the returned Url.
        // customerKey defaults to the current user, so in a UI/event handler you just pass the offer id.
        var link = await app.Payments.CreatePaymentLinkAsync(offerId: "pro");
        await ClientFunctions.OpenExternalUrlAsync(link.Url);
        #endregion
    }

    public void AllowAnonymous()
    {
        #region example:payments-anonymous
        app.Payments.AllowAnonymousPayments = true;   // accept guest payments (e.g. anonymous tips)
        #endregion
    }

    public async Task CreateOfferAsync()
    {
        #region example:payments-create-offer
        await app.Payments.CreateOfferAsync(new OfferSpec("pro", "Pro",
            new OfferPriceSpec(AmountMinor: 999, Currency: "eur", Kind: PriceKind.Recurring, Interval: PriceInterval.Month)));
        // one-time offer: new OfferPriceSpec(500, "eur", PriceKind.OneTime)
        #endregion
    }

    public async Task UpgradeCreditAsync()
    {
        #region example:payments-upgrade-credit
        // The customer already bought level1; charge only the difference for level2.
        // Credit level1's price, not the payment's AmountMinor: when Link sells, AmountMinor also holds the tax Link added.
        var offers = await app.Payments.ListOffersAsync();
        long PriceOf(string offerId) => offers.Single(o => o.OfferId == offerId).Prices[0].AmountMinor;
        var payments = await app.Payments.ListPaymentsAsync();
        var ownsLevel1 = payments.Any(p => p.OfferId == "level1" && p.Status == PaymentStatus.Paid && p.AmountRefundedMinor == 0);
        var credit = ownsLevel1 ? PriceOf("level1") : 0;

        var link = await app.Payments.CreatePaymentLinkAsync("level2", amountMinorOverride: PriceOf("level2") - credit);
        await ClientFunctions.OpenExternalUrlAsync(link.Url);
        #endregion
    }

    public async Task ChangeOfferAsync(string subscriptionId)
    {
        #region example:payments-change-offer
        var change = await app.Payments.ChangeSubscriptionOfferAsync(subscriptionId, "level2");
        #endregion

        Log.Instance.Debug($"{change}");
    }

    public async Task ResumeAsync(string subscriptionId)
    {
        #region example:payments-resume
        var resume = await app.Payments.ResumeSubscriptionAsync(subscriptionId);
        #endregion

        Log.Instance.Debug($"{resume}");
    }

    public async Task PromotionCodesAsync()
    {
        #region example:payments-promotion-codes
        var link = await app.Payments.CreatePaymentLinkAsync("pro", allowPromotionCodes: true);
        #endregion

        Log.Instance.Debug($"{link}");
    }

    public void RouteEvents()
    {
        #region example:payments-route-events
        app.Payments.PaymentEventReceived += evt => evt.Type switch
        {
            PaymentEventType.PaymentPaid           => FulfilAsync(evt),
            PaymentEventType.SubscriptionRenewed   => ExtendAsync(evt),
            PaymentEventType.SubscriptionCanceled  => RevokeAsync(evt),
            PaymentEventType.PaymentRefunded       => OnRefundAsync(evt),
            _ => Task.CompletedTask,
        };
        #endregion
    }

    public void Disputes()
    {
        #region example:payments-disputes
        // IKON takes no access away for a dispute: the app decides. Here a customer with an open dispute is
        // blocked (checked next to IsEntitled), and unblocked when the dispute is won or the inquiry ends.
        app.Payments.PaymentEventReceived += async evt =>
        {
            if (!evt.Payload().TryGetProperty("appCustomerKey", out var customer) || customer.GetString() is not { } customerKey)
            {
                return;
            }

            switch (evt.Type)
            {
                case PaymentEventType.DisputeOpened:
                {
                    await BlockCustomerAsync(customerKey);
                    break;
                }
                case PaymentEventType.DisputeWon or PaymentEventType.DisputeClosed:
                {
                    await UnblockCustomerAsync(customerKey);
                    break;
                }
            }
        };
        #endregion
    }

    public void Entitlement(UIView view)
    {
        #region example:payments-entitlement
        if (app.Payments.IsEntitled("pro"))
        {
            view.Text([Text.Body], "✨ Pro feature");
        }
        #endregion
    }

    public async Task ReceiptAsync(UIView view, string paymentId)
    {
        #region example:payments-receipt
        var receipt = await app.Payments.RequestReceiptAsync(paymentId);
        if (!string.IsNullOrEmpty(receipt.Url))
        {
            await ClientFunctions.OpenExternalUrlAsync(receipt.Url);   // hosted receipt page
        }
        else if (receipt.Pdf is { Length: > 0 } pdf)
        {
            // The provider returned downloadable bytes — offer them with a DownloadFile action.
            view.ActionButton([Button.OutlineSm], action: ActionKind.DownloadFile,
                options: new DownloadFileActionOptions { FileName = "receipt.pdf", Data = pdf },
                content: v => v.Text([Text.BodySm], "Download receipt"));
        }
        #endregion
    }
}

public class PaymentsGatingExamples
{
    #region example:payments-gating
    [Function(Visibility = FunctionVisibility.External)]
    [PaymentsRequireEntitlement("pro")]   // deny code: payments_entitlement_required
    public string ProOnlyReport() => "the paid-tier report";
    #endregion
}
