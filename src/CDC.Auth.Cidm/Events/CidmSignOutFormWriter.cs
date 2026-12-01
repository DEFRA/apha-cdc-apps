using System.Text.Encodings.Web;

namespace CDC.Auth.Cidm.Events;

/// <summary>
/// Builds the DEFRA CIDM-recommended auto-submitting POST sign-out form. A plain GET redirect risks
/// exceeding browser URL length limits once id_token_hint is included (it grows with the relationships/
/// roles claims), and a fetch/XHR POST is blocked by CORS - so an auto-submitting HTML form is what the
/// onboarding guide itself recommends and demonstrates.
/// </summary>
internal static class CidmSignOutFormWriter
{
    /// <param name="endSessionEndpoint">CIDM's end-session endpoint the form posts to.</param>
    /// <param name="idTokenHint">The user's ID token, which lets CIDM honour the post-logout redirect.</param>
    /// <param name="postLogoutRedirectUri">Where CIDM sends the user once signed out.</param>
    /// <param name="state">The protected state CIDM echoes back on that redirect.</param>
    /// <param name="scriptNonce">The response's Content-Security-Policy nonce. The policy blocks an inline script without it, which
    /// leaves the user on a blank page, so it goes on the auto-submit script.</param>
    /// <returns>The HTML page that submits the form on load.</returns>
    public static string WriteForm(string endSessionEndpoint, string? idTokenHint, string? postLogoutRedirectUri, string? state, string? scriptNonce = null)
    {
        var encoder = HtmlEncoder.Default;
        var nonceAttribute = string.IsNullOrEmpty(scriptNonce) ? string.Empty : $" nonce=\"{encoder.Encode(scriptNonce)}\"";

        return $"""
            <!DOCTYPE html>
            <html lang="en">
            <head><meta charset="utf-8" /><title>Signing out</title></head>
            <body>
              <form id="cidmSignOutForm" action="{encoder.Encode(endSessionEndpoint)}" method="POST">
                <input type="hidden" name="id_token_hint" value="{encoder.Encode(idTokenHint ?? string.Empty)}" />
                <input type="hidden" name="post_logout_redirect_uri" value="{encoder.Encode(postLogoutRedirectUri ?? string.Empty)}" />
                <input type="hidden" name="state" value="{encoder.Encode(state ?? string.Empty)}" />
                <noscript>
                  <p>Select Continue to finish signing out.</p>
                  <input type="submit" value="Continue" />
                </noscript>
              </form>
              <script{nonceAttribute}>document.getElementById('cidmSignOutForm').submit();</script>
            </body>
            </html>
            """;
    }
}
