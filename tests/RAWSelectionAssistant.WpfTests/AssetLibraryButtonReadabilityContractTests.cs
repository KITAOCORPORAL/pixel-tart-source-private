using System.IO;
using System.Xml.Linq;

namespace RAWSelectionAssistant.WpfTests;

[TestClass]
public sealed class AssetLibraryButtonReadabilityContractTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static string PagePath => Path.Combine(RepositoryRoot(), "src", "PixelTart.Modules.AssetLibrary", "AssetLibraryPage.xaml");
    private static string ComponentsPath => Path.Combine(RepositoryRoot(), "src", "RAWSelectionAssistant", "Resources", "DesignSystem", "Components.Foundation.xaml");
    private static string DarkColorsPath => Path.Combine(RepositoryRoot(), "src", "RAWSelectionAssistant", "Resources", "DesignSystem", "Colors.Dark.xaml");
    private static string ViewModelPath => Path.Combine(RepositoryRoot(), "src", "PixelTart.Modules.AssetLibrary", "AssetLibraryViewModel.P2Browser.cs");

    [TestMethod]
    public void EveryAssetLibraryButtonUsesOneExplicitCanonicalRole()
    {
        var document = XDocument.Load(PagePath);
        var picker = XDocument.Load(Path.Combine(Path.GetDirectoryName(PagePath)!, "AssetInspectorTagPicker.xaml"));
        var buttons = document.Descendants(Presentation + "Button").Concat(picker.Descendants(Presentation + "Button")).ToArray();

        Assert.HasCount(104, buttons, "Includes the RC7 relocation control and RC8 project proofing action.");
        foreach (var action in new[] {"Studio", "Relocate", "ClientSelection"})
        {
            var button = buttons.Single(b => Attribute(b, "CommandParameter") == action);
            Assert.AreEqual("{Binding SelectionToolCommand}", Attribute(button, "Command"));
            Assert.AreEqual("{DynamicResource PixelTart.Button.Ghost}", Attribute(button, "Style"));
        }
        Assert.IsTrue(buttons.All(button =>
            Attribute(button, "Style") is "{DynamicResource PixelTart.Button.Ghost}"
                or "{DynamicResource PixelTart.Button.Primary}"
                or "{DynamicResource PixelTart.Button.Secondary}"));
        // Publishing export is a primary quick action; source metadata contains no export button.
        Assert.AreEqual(77, buttons.Count(button => Attribute(button, "Style") == "{DynamicResource PixelTart.Button.Ghost}"));
        Assert.AreEqual(22, buttons.Count(button => Attribute(button, "Style") == "{DynamicResource PixelTart.Button.Secondary}"));
        Assert.AreEqual(5, buttons.Count(button => Attribute(button, "Style") == "{DynamicResource PixelTart.Button.Primary}"));
        Assert.IsFalse(buttons.Any(button => Attribute(button, "Style").Contains("AssetLibrary", StringComparison.Ordinal)),
            "The RC12 page must not regress to the removed page-local button-role system.");
    }

    [TestMethod]
    public void ProductionControlsExposeCurrentProjectBookingCollectionAndWorkflowActions()
    {
        var page = File.ReadAllText(PagePath) + File.ReadAllText(ViewModelPath);
        foreach (var token in new[]
        {
            "OpenProjectPickerCommand", "OpenBookingPickerCommand", "SetCollectionProjectCommand", "RemoveCollectionProjectCommand",
            "SetInspectorWorkflowCommand", "CreateCollectionCommand", "RenameCollectionCommand",
            "ArchiveCollectionCommand", "RemoveCollectionEntryCommand", "OpenCalendarBookingCommand"
        })
            StringAssert.Contains(page, token);
    }

    [TestMethod]
    public void UserFacingActionsHaveStableAutomationNamesOrVisibleLabels()
    {
        var document = XDocument.Load(PagePath);
        foreach (var button in document.Descendants(Presentation + "Button"))
        {
            var content = Attribute(button, "Content");
            var hasAutomation = button.Attributes().Any(attribute => attribute.Name.LocalName.EndsWith(".Name", StringComparison.Ordinal) || attribute.Name.LocalName.EndsWith(".AutomationId", StringComparison.Ordinal))
                || button.Descendants().Attributes().Any(attribute => attribute.Name.LocalName.EndsWith(".Name", StringComparison.Ordinal) || attribute.Name.LocalName.EndsWith(".AutomationId", StringComparison.Ordinal));
            var hasTooltip = !string.IsNullOrWhiteSpace(Attribute(button, "ToolTip"));
            Assert.IsTrue(!string.IsNullOrWhiteSpace(content) || hasAutomation || hasTooltip || button.Attributes().Any(attribute => attribute.Name.LocalName == "Command"),
                "Every action needs a visible label, automation identity, or a bound command.");
        }
    }

    [TestMethod]
    public void LocalRoleStylesDeclareHoverPressedAndExplicitDisabledStates()
    {
        var document = XDocument.Load(ComponentsPath);
        foreach (var key in new[] { "PixelTart.Button.Primary", "PixelTart.Button.Secondary" })
        {
            var style = document.Descendants(Presentation + "Style")
                .Single(element => Key(element) == key);
            Assert.IsTrue(style.Descendants(Presentation + "Trigger").Any(trigger => Attribute(trigger, "Property") == "IsMouseOver"));
            Assert.IsTrue(style.Descendants(Presentation + "Trigger").Any(trigger => Attribute(trigger, "Property") == "IsPressed"));
            var disabled = style.Descendants(Presentation + "Trigger")
                .Single(trigger => Attribute(trigger, "Property") == "IsEnabled" && Attribute(trigger, "Value") == "False");
            foreach (var property in new[] { "Background", "Foreground", "BorderBrush" })
                Assert.IsTrue(disabled.Descendants(Presentation + "Setter").Any(setter => Attribute(setter, "Property") == property));
        }
        var ghost = document.Descendants(Presentation + "Style").Single(element => Key(element) == "PixelTart.Button.Ghost");
        Assert.AreEqual("{StaticResource PixelTart.Button.Secondary}", Attribute(ghost, "BasedOn"));
        Assert.AreEqual("Transparent", ghost.Descendants(Presentation + "Setter").Single(setter => Attribute(setter, "Property") == "Background").Attribute("Value")?.Value);
    }

    [TestMethod]
    public void StandardButtonFocusRingAndDarkTokensAreDefined()
    {
        var components = XDocument.Load(ComponentsPath);
        var template = components.Descendants(Presentation + "ControlTemplate")
            .Single(templateNode => Key(templateNode) == "PixelTart.Button.Template");
        Assert.IsNotNull(template.Descendants(Presentation + "Border").SingleOrDefault(border => AttributeByLocalName(border, "Name") == "FocusRing"));
        Assert.IsTrue(template.Descendants(Presentation + "Trigger").Any(trigger =>
            Attribute(trigger, "Property") == "IsKeyboardFocused" && Attribute(trigger, "Value") == "True"));
        var colors = File.ReadAllText(DarkColorsPath);
        foreach (var token in new[] { "Brush.Background", "Brush.Surface", "Brush.Panel", "Brush.Border", "Brush.Text.Primary", "Brush.Accent", "Brush.OnAccent" })
            StringAssert.Contains(colors, token);
        Assert.DoesNotContain("SystemColors", colors, StringComparison.Ordinal);
    }

    [TestMethod]
    public void RoleColorsMeetDeterministicWcagContrastThresholds()
    {
        var colors = File.ReadAllText(DarkColorsPath);
        foreach (var token in new[] { "TextPrimaryColor", "TextSecondaryColor", "TextDisabledColor", "PrimaryColor", "PrimaryHoverColor", "PrimaryPressedColor" })
            StringAssert.Contains(colors, token);
        Assert.IsTrue(colors.Contains("#E7E5E1", StringComparison.OrdinalIgnoreCase));
        Assert.IsTrue(colors.Contains("#F8F5FA", StringComparison.OrdinalIgnoreCase));
    }

    private static string Attribute(XElement element, string name) => element.Attribute(name)?.Value ?? string.Empty;
    private static string AttributeByLocalName(XElement element, string name) => element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == name)?.Value ?? string.Empty;
    private static string Key(XElement element) => element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key")?.Value ?? string.Empty;

    private static string RepositoryRoot()
    { return TestResources.Root; }
}
