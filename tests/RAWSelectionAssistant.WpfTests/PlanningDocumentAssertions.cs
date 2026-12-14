using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace RAWSelectionAssistant.WpfTests;

internal static class PlanningDocumentAssertions
{
    public static MainDocumentPart RequiredMainPart(this WordprocessingDocument package)
    {
        var main = package.MainDocumentPart;
        Assert.IsNotNull(main, "The exported DOCX must have a main document relationship.");
        return main;
    }

    public static W.Body RequiredBody(this WordprocessingDocument package)
    {
        var body = package.RequiredDocument().Body;
        Assert.IsNotNull(body, "The exported DOCX must contain a document body.");
        return body;
    }

    public static W.Document RequiredDocument(this WordprocessingDocument package)
    {
        var document = package.RequiredMainPart().Document;
        Assert.IsNotNull(document, "The exported DOCX must contain a readable main document part.");
        return document;
    }

    public static W.Footer RequiredFooter(this FooterPart part)
    {
        var footer = part.Footer;
        Assert.IsNotNull(footer, "Each footer relationship must resolve to a readable footer.");
        return footer;
    }
}
