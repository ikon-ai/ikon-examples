public class AddressTests
{
    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///etc/passwd")]
    [InlineData("ftp://example.com/a")]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://2130706433/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://localhost/")]
    [InlineData("http://printer.local/")]
    [InlineData("http://metadata.google.internal/")]
    [InlineData("https://example.com:8080/")]
    [InlineData("https://bank.fi@evil.example/")]
    public void Only_public_web_addresses_are_opened(string address) => Assert.Null(Address.Clean(address));

    [Theory]
    [InlineData("/rooms#top", "https://hotel.example/rooms")]
    [InlineData("//other.example/a", "https://other.example/a")]
    [InlineData("http://10.0.0.1/admin", null)]
    [InlineData("mailto:a@b.example", null)]
    public void A_link_or_a_redirect_is_read_from_its_page(string link, string? whole) => Assert.Equal(whole, Address.Clean(link, "https://hotel.example/en/"));

    [Theory]
    [InlineData("https://track.ads.example/t?epi=9&url=https%3A%2F%2Fhotel.example%2Fa%3Fid%3D1", "https://hotel.example/a?id=1")]
    [InlineData("https://track.ads.example/t?url=http%3A%2F%2F127.0.0.1%2F", "https://track.ads.example/t?url=http%3A%2F%2F127.0.0.1%2F")]
    [InlineData("https://hotel.example/book?url=rooms", "https://hotel.example/book?url=rooms")]
    public void An_advertisers_link_is_opened_at_the_address_inside(string link, string opened) => Assert.Equal(opened, Address.Clean(link));

    [Theory]
    [InlineData("hotel.example", "hotel.example")]
    [InlineData("xn--mkit-5qa.fi", "mökit.fi")]
    [InlineData("mökit.fi", "mökit.fi")]
    [InlineData("xn--pple-43d.com", "xn--pple-43d.com")]
    [InlineData("\u0430pple.com", "xn--pple-43d.com")]
    public void A_name_with_letters_that_only_look_latin_is_shown_in_its_coded_form(string host, string shown) => Assert.Equal(shown, Address.Shown(host));

    [Fact]
    public void One_page_isnt_visited_twice_by_two_addresses()
    {
        Assert.True(Address.IsSame("https://www.a.example/x/?utm_source=q", "http://a.example/x"));
        Assert.False(Address.IsSame("https://a.example/x?id=1", "https://a.example/x?id=2"));
    }
}
