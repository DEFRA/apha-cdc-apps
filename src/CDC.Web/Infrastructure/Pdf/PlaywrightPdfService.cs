using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Playwright;

namespace CDC.Web.Infrastructure.Pdf;

/// <summary>
/// Renders HTML to PDF with Playwright's headless Chromium. One browser is shared for the
/// application's lifetime and its pages are reused between renders, since creating a page costs far more than printing into one;
/// concurrent renders are capped because Chromium is memory-hungry. A browser that has exited is replaced by a new one.
/// </summary>
public sealed partial class PlaywrightPdfService : IPlaywrightPdfService, IAsyncDisposable
{
    private static readonly byte[] PdfSignature = "%PDF"u8.ToArray();

    // Creating a Chromium page costs far more than printing into one (about 2s against under 0.7s on a developer machine, with the
    // report HTML already built), so a page is kept after a successful render and the next render reuses it. A page is only ever
    // held by one render at a time, and the reports are self-contained HTML with no script, storage or network.
    private readonly ConcurrentStack<RenderPage> idlePages = new();

    private readonly ILogger<PlaywrightPdfService> logger;
    private readonly Func<CancellationToken, Task<IBrowser>> launchBrowser;
    private readonly string? browserChannel;
    private readonly SemaphoreSlim renderSlots;
    private readonly SemaphoreSlim browserLock = new(1, 1);
    private IPlaywright? playwright;
    private IBrowser? browser;

    /// <summary>Initialises a new instance of the <see cref="PlaywrightPdfService"/> class.</summary>
    /// <param name="configuration">Supplies <c>PdfGeneration:MaxConcurrentRenders</c> (default 2) and
    /// <c>PdfGeneration:BrowserChannel</c> (default: Playwright's headless shell).</param>
    /// <param name="logger">Structured logger.</param>
    public PlaywrightPdfService(IConfiguration configuration, ILogger<PlaywrightPdfService> logger)
        : this(configuration, logger, launchBrowser: null)
    {
    }

    /// <summary>Initialises a new instance of the <see cref="PlaywrightPdfService"/> class that starts its browser with
    /// <paramref name="launchBrowser"/>, or with Playwright's Chromium when that is <see langword="null"/>.</summary>
    internal PlaywrightPdfService(
        IConfiguration configuration,
        ILogger<PlaywrightPdfService> logger,
        Func<CancellationToken, Task<IBrowser>>? launchBrowser)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        this.logger = logger;
        browserChannel = configuration["PdfGeneration:BrowserChannel"];
        this.launchBrowser = launchBrowser ?? (_ => LaunchChromiumAsync());
        renderSlots = new(Math.Max(1, configuration.GetValue("PdfGeneration:MaxConcurrentRenders", 2)));
    }

    /// <inheritdoc />
    public async Task<byte[]> RenderAsync(string html, PdfRenderOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(html);
        ArgumentNullException.ThrowIfNull(options);

        await renderSlots.WaitAsync(cancellationToken);

        try
        {
            var chromium = await GetBrowserAsync(cancellationToken);

            try
            {
                return await PrintAsync(chromium, html, options);
            }
            catch (PlaywrightException exception)
            {
                // Chromium can exit while still reported as connected, which shows up here as a Playwright error
                // (its TargetClosedException is internal), so one new browser gets a second try.
                LogBrowserClosed(exception);
                await DiscardBrowserAsync(chromium, cancellationToken);

                return await PrintAsync(await GetBrowserAsync(cancellationToken), html, options);
            }
        }
        catch (Exception exception) when (exception is PlaywrightException or TimeoutException)
        {
            LogRenderFailed(exception);

            throw new PdfRenderException("The PDF could not be rendered by the browser.", exception);
        }
        finally
        {
            renderSlots.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        while (idlePages.TryPop(out var idle))
        {
            await CloseQuietlyAsync(idle);
        }

        if (browser is not null)
        {
            await CloseQuietlyAsync(browser);
        }

        playwright?.Dispose();
        renderSlots.Dispose();
        browserLock.Dispose();
    }

    private async Task<byte[]> PrintAsync(IBrowser chromium, string html, PdfRenderOptions options)
    {
        var page = await RentPageAsync(chromium);
        var reusable = false;

        try
        {
            await page.Page.SetContentAsync(html, new PageSetContentOptions { WaitUntil = WaitUntilState.Load });

            var pdf = await page.Page.PdfAsync(BuildPdfOptions(options));

            if (pdf.Length < PdfSignature.Length || !pdf.AsSpan(0, PdfSignature.Length).SequenceEqual(PdfSignature))
            {
                throw new PdfRenderException("The browser returned data that is not a PDF.");
            }

            reusable = true;

            return pdf;
        }
        finally
        {
            if (reusable)
            {
                idlePages.Push(page);
            }
            else
            {
                await CloseQuietlyAsync(page);
            }
        }
    }

    // A kept page belongs to the browser that made it; one left by a browser that has since been replaced is closed, not used.
    private async Task<RenderPage> RentPageAsync(IBrowser chromium)
    {
        while (idlePages.TryPop(out var idle))
        {
            if (ReferenceEquals(idle.Browser, chromium))
            {
                return idle;
            }

            await CloseQuietlyAsync(idle);
        }

        var context = await chromium.NewContextAsync();

        try
        {
            return new RenderPage(chromium, context, await context.NewPageAsync());
        }
        catch
        {
            await context.DisposeAsync();

            throw;
        }
    }

    private sealed record RenderPage(IBrowser Browser, IBrowserContext Context, IPage Page);

    // Tagged, so the PDF carries its structure (headings, tables, alt text) and document language for assistive technology.
    internal static PagePdfOptions BuildPdfOptions(PdfRenderOptions options)
    {
        var displayHeaderFooter = options.HeaderHtml is not null || options.FooterHtml is not null;

        return new PagePdfOptions
        {
            Format = "A4",
            PrintBackground = true,
            Tagged = true,
            Outline = options.GenerateOutline,
            PreferCSSPageSize = options.PreferCssPageSize,
            DisplayHeaderFooter = displayHeaderFooter,
            HeaderTemplate = options.HeaderHtml ?? "<span></span>",
            FooterTemplate = options.FooterHtml ?? "<span></span>",
            Margin = new Margin
            {
                Top = Millimetres(options.MarginTopMm),
                Bottom = Millimetres(options.MarginBottomMm),
                Left = Millimetres(options.MarginLeftMm),
                Right = Millimetres(options.MarginRightMm)
            }
        };
    }

    private static string Millimetres(double value) => string.Create(CultureInfo.InvariantCulture, $"{value}mm");

    // No channel runs Playwright's headless shell, which the CDC.Web Dockerfile installs. Playwright starts Chromium with its sandbox off by default.
    internal static BrowserTypeLaunchOptions BuildLaunchOptions(string? browserChannel) => new()
    {
        Headless = true,
        Channel = string.IsNullOrWhiteSpace(browserChannel) ? null : browserChannel.Trim()
    };

    private async Task<IBrowser> GetBrowserAsync(CancellationToken cancellationToken)
    {
        if (browser is { IsConnected: true } running)
        {
            return running;
        }

        await browserLock.WaitAsync(cancellationToken);

        try
        {
            if (browser is { IsConnected: true } started)
            {
                return started;
            }

            if (browser is not null)
            {
                LogBrowserRestarting();
                await CloseQuietlyAsync(browser);
            }

            browser = await launchBrowser(cancellationToken);
            LogBrowserStarted();

            return browser;
        }
        finally
        {
            browserLock.Release();
        }
    }

    // Only the browser that failed is dropped; another render may already have replaced it.
    private async Task DiscardBrowserAsync(IBrowser failed, CancellationToken cancellationToken)
    {
        await browserLock.WaitAsync(cancellationToken);

        try
        {
            if (ReferenceEquals(browser, failed))
            {
                browser = null;
                await CloseQuietlyAsync(failed);
            }
        }
        finally
        {
            browserLock.Release();
        }
    }

    // A page whose context cannot be closed (its browser may be gone) must not hide why it was being closed.
    private async Task CloseQuietlyAsync(RenderPage page)
    {
        try
        {
            await page.Context.DisposeAsync();
        }
        catch (PlaywrightException exception)
        {
            LogBrowserCloseFailed(exception);
        }
    }

    // A browser that has already exited may refuse to close; that must not stop a new one starting.
    private async Task CloseQuietlyAsync(IBrowser closing)
    {
        try
        {
            await closing.DisposeAsync();
        }
        catch (PlaywrightException exception)
        {
            LogBrowserCloseFailed(exception);
        }
    }

    private async Task<IBrowser> LaunchChromiumAsync()
    {
        playwright ??= await Playwright.CreateAsync();

        return await playwright.Chromium.LaunchAsync(BuildLaunchOptions(browserChannel));
    }

    [LoggerMessage(EventId = 2600, Level = LogLevel.Information, Message = "Playwright Chromium started for PDF rendering")]
    private partial void LogBrowserStarted();

    [LoggerMessage(EventId = 2601, Level = LogLevel.Error, Message = "PDF rendering failed")]
    private partial void LogRenderFailed(Exception exception);

    [LoggerMessage(EventId = 2602, Level = LogLevel.Warning, Message = "The PDF browser had exited; starting a new one")]
    private partial void LogBrowserRestarting();

    [LoggerMessage(EventId = 2603, Level = LogLevel.Warning, Message = "The PDF browser failed during a render; retrying with a new browser")]
    private partial void LogBrowserClosed(Exception exception);

    [LoggerMessage(EventId = 2604, Level = LogLevel.Warning, Message = "The PDF browser could not be closed")]
    private partial void LogBrowserCloseFailed(Exception exception);
}
