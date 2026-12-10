using PdfSharp.Fonts;

namespace LocalLeadAi.Api;

// Liberation Sans is metrically compatible with the existing Arial export layout.
public sealed class LinuxFontResolver : IFontResolver
{
    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) =>
        new($"LiberationSans-{(bold ? (italic ? "BoldItalic" : "Bold") : (italic ? "Italic" : "Regular"))}");

    public byte[] GetFont(string faceName)
    {
        if (!new[] { "LiberationSans-Regular", "LiberationSans-Bold", "LiberationSans-Italic", "LiberationSans-BoldItalic" }.Contains(faceName))
            throw new ArgumentException("Unsupported export font.", nameof(faceName));
        return File.ReadAllBytes($"/usr/share/fonts/truetype/liberation/{faceName}.ttf");
    }
}
