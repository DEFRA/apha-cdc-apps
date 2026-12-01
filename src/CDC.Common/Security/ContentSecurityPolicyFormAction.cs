using Microsoft.AspNetCore.Http;

namespace CDC.Common.Security;

/// <summary>
/// Lets a response opt out of the Content-Security-Policy form-action directive. The browser checks form-action against the
/// form's address and against every redirect that follows the post, so a sign-out form that CIDM answers with a chain of
/// redirects through other hosts is blocked part-way and leaves the user on a blank page.
/// </summary>
/// <remarks>
/// Only for a page the server builds entirely itself, whose single form posts to the identity provider's end-session endpoint
/// and whose values are all encoded. The script-src, frame-ancestors and other directives still apply.
/// </remarks>
public static class ContentSecurityPolicyFormAction
{
    /// <summary>The <see cref="HttpContext.Items"/> key the security headers middleware reads.</summary>
    public const string ItemKey = "CDC.Web.Security.CspFormRedirectsAllowed";

    /// <summary>Leaves form-action out of this response's policy. Call before the response starts.</summary>
    /// <param name="context">The request.</param>
    public static void AllowRedirectChain(HttpContext context) => context.Items[ItemKey] = true;

    /// <summary>Gets whether this response's policy leaves out form-action.</summary>
    /// <param name="context">The request.</param>
    /// <returns><see langword="true"/> when <see cref="AllowRedirectChain"/> was called for this response.</returns>
    public static bool IsAllowed(HttpContext context) => context.Items[ItemKey] is true;
}
