public partial class Validation
{
    // validation/validate_standalone.py redeems a ticket for this subject and checks the session runs as its user
    internal const string StandaloneTicketSubject = "validation-ticket-person";

    private const string SignInTicketsVariable = "VALIDATION_SIGN_IN_TICKETS";

    // Anyone can call it, and its ticket signs the caller in without the identity provider. So it answers only
    // on a standalone run whose environment asks for it, as the battery's first run does, and signs in only one
    // made-up person
    [HttpPost("/standalone-sign-in-ticket", Auth = EndpointAuth.Public)]
    public async Task<HttpResult> IssueStandaloneSignInTicket()
    {
        if (!IsStandaloneRun() || Environment.GetEnvironmentVariable(SignInTicketsVariable) != "1")
        {
            return new HttpResult(404, "", "text/plain");
        }

        var ticket = await app.SignIn.IssueTicketAsync(StandaloneTicketSubject, "Ticket Person");
        return HttpResult.Ok(new { ticket = ticket.Ticket, userId = ticket.UserId, expiresAt = ticket.ExpiresAt });
    }
}
