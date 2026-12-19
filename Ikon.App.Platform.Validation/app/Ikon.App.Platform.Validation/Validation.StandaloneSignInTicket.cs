public partial class Validation
{
    // validation/validate_standalone.py redeems a ticket for this subject and checks the session runs as its user
    internal const string StandaloneTicketSubject = "validation-ticket-person";

    // Anyone can call it, so it signs in only one made-up person, and only on a standalone run: in IKON's
    // cloud a ticket signs a person into the deployed app, and this endpoint would hand one to every caller
    [HttpPost("/standalone-sign-in-ticket", Auth = EndpointAuth.Public)]
    public async Task<HttpResult> IssueStandaloneSignInTicket()
    {
        if (!IsStandaloneRun())
        {
            return new HttpResult(404, "", "text/plain");
        }

        var ticket = await app.SignIn.IssueTicketAsync(StandaloneTicketSubject, "Ticket Person");
        return HttpResult.Ok(new { ticket = ticket.Ticket, userId = ticket.UserId, expiresAt = ticket.ExpiresAt });
    }
}
