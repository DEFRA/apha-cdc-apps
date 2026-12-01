using Microsoft.AspNetCore.Http;

namespace CDC.Common.Security;

/// <summary>
/// The per-response Content-Security-Policy nonce, shared so that a page written outside the Razor layout - such as the
/// auto-submitting sign-out form - can put it on its inline script. Without it the policy blocks the script.
/// </summary>
public static class ContentSecurityPolicyNonce
{
    /// <summary>The <see cref="HttpContext.Items"/> key the security headers middleware stores the nonce under.</summary>
    public const string ItemKey = "CDC.Web.Security.CspNonce";

    /// <summary>Gets this response's nonce.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The nonce, or an empty string when no policy is applied to the response.</returns>
    public static string Get(HttpContext context) => context.Items[ItemKey] as string ?? string.Empty;
}
