namespace CDC.Web.Features.ReportRegeneration;

/// <summary>Tells a stored report this application generated from one the legacy site generated.</summary>
public static class StoredReportOrigin
{
    // Headless Chromium writes "/Producer (Skia/PDF m<version>)" uncompressed; the legacy site wrote "TallPDF.NET".
    private static readonly byte[] ChromiumProducer = "Skia/PDF"u8.ToArray();

    /// <summary>Gets a value indicating whether this application generated the PDF, so it already holds the current links.</summary>
    /// <param name="pdf">The stored PDF.</param>
    /// <returns><see langword="true"/> when headless Chromium produced it.</returns>
    public static bool IsGeneratedByThisApplication(ReadOnlySpan<byte> pdf) => pdf.IndexOf(ChromiumProducer) >= 0;
}
