using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace AxureWriteMcp;

[McpServerToolType]
public sealed class AxureWriteTools
{
    private readonly AxureBridge _bridge;

    public AxureWriteTools(AxureBridge bridge)
    {
        _bridge = bridge;
    }

    private static string RunJson(Func<object> action)
    {
        try
        {
            var result = action();
            return JsonSerializer.Serialize(result, AxureBridge.JsonOptions);
        }
        catch (Exception ex)
        {
            PluginHost.Log($"Tool execution error: {ex.GetType().Name}");
            throw new McpException(ex.Message);
        }
    }

    private static Guid ParseGuid(string value, string paramName)
    {
        if (!Guid.TryParse(value, out var g))
        {
            throw new McpException($"'{value}' is not a valid {paramName} GUID.");
        }
        return g;
    }

    private static Guid? ParseOptionalGuid(string? value, string paramName)
        => string.IsNullOrWhiteSpace(value) ? null : ParseGuid(value, paramName);

    [McpServerTool(Name = "create_document")]
    [Description("Creates a new blank Axure RP document (.rp) in the running Axure RP application.")]
    public string CreateDocument(
        [Description("If true and a document is already open, opens the new document in a new Axure window.")] bool openNewWindow = false)
        => RunJson(() => _bridge.CreateNewDocument(openNewWindow));

    [McpServerTool(Name = "save_document")]
    [Description("Commits live canvas edits and saves the Axure RP (.rp) document to disk. Pass filePath when saving an untitled document for the first time or to Save As a new .rp file.")]
    public string SaveDocument(
        [Description("Document id from list_documents, or 'active' for the current document.")] string documentId = "active",
        [Description("Optional absolute file path (e.g. '/path/to/design.rp') for Save As or first-time save.")] string? filePath = null)
        => RunJson(() => _bridge.SaveDocument(documentId, filePath));

    [McpServerTool(Name = "create_page")]
    [Description("Creates a new page (or sitemap folder) in the Axure RP document and optionally opens it on the active canvas.")]
    public string CreatePage(
        [Description("Name of the new page or folder.")] string name,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active",
        [Description("Optional parent pageId or folderId from get_sitemap to nest under; omit for root level.")] string? parentId = null,
        [Description("Set true to create a sitemap folder instead of a page.")] bool isFolder = false,
        [Description("Switch Axure's active canvas tab to the newly created page immediately.")] bool openOnCanvas = true)
        => RunJson(() => _bridge.CreatePage(documentId, name, parentId, isFolder, openOnCanvas));

    [McpServerTool(Name = "rename_page")]
    [Description("Renames an existing page or folder in the Axure RP sitemap.")]
    public string RenamePage(
        [Description("Page id or folder id from get_sitemap.")] string pageId,
        [Description("New name for the page or folder.")] string newName,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.RenamePage(documentId, ParseGuid(pageId, "pageId"), newName));

    [McpServerTool(Name = "delete_page")]
    [Description("Deletes a page or folder from the Axure RP sitemap.")]
    public string DeletePage(
        [Description("Page id or folder id from get_sitemap.")] string pageId,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.DeletePage(documentId, ParseGuid(pageId, "pageId")));

    [McpServerTool(Name = "open_page")]
    [Description("Opens/switches the live Axure RP canvas editor to the specified page or component (master).")]
    public string OpenPage(
        [Description("Page id (from get_sitemap) or componentId (from list_components).")] string packageId,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.OpenPage(documentId, ParseGuid(packageId, "packageId")));

    [McpServerTool(Name = "create_widget")]
    [Description("Creates a single native editable widget on a page, component, or dynamic panel state in Axure RP, with full position, size, text, and visual styling. For creating many widgets at once, prefer batch_upsert_widgets.")]
    public string CreateWidget(
        [Description("Page or component packageId from get_sitemap / list_components.")] string packageId,
        [Description("Widget type: rectangle, rounded_rect, card, ellipse, placeholder, label, paragraph, heading_1, heading_2, heading_3, line_horizontal, line_vertical, sticky_note, diamond, database, button, primary_button, text_field, text_area, checkbox, radio_button, droplist, list_box, dynamic_panel, image, inline_frame.")] string type = "rectangle",
        [Description("X coordinate in pixels.")] double x = 0,
        [Description("Y coordinate in pixels.")] double y = 0,
        [Description("Width in pixels.")] double? width = null,
        [Description("Height in pixels.")] double? height = null,
        [Description("Widget layer name shown in Axure Outline.")] string? name = null,
        [Description("Text content or input value/label inside the widget.")] string? text = null,
        [Description("Background fill color (#RRGGBB, #RRGGBBAA, or 'transparent').")] string? fillColor = null,
        [Description("Text/font color (#RRGGBB).")] string? fontColor = null,
        [Description("Border stroke color (#RRGGBB or 'transparent').")] string? borderColor = null,
        [Description("Border thickness in pixels (0 for no border).")] double? borderWidth = null,
        [Description("Corner radius in pixels.")] double? cornerRadius = null,
        [Description("Font size in pt/px.")] double? fontSize = null,
        [Description("Font family name (e.g. 'Inter', 'PingFang SC', 'Arial').")] string? fontName = null,
        [Description("Bold text.")] bool? bold = null,
        [Description("Horizontal text alignment: left, center, right.")] string? horizontalAlign = null,
        [Description("Vertical text alignment: top, middle, bottom.")] string? verticalAlign = null,
        [Description("Widget opacity from 0.0 to 1.0.")] double? opacity = null,
        [Description("Initial visibility on canvas/prototype.")] bool? visible = null,
        [Description("Optional sub-diagram id when placing inside a Dynamic Panel state.")] string? diagramId = null,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
    {
        var spec = new WidgetSpec
        {
            Type = type,
            X = x,
            Y = y,
            Width = width,
            Height = height,
            Name = name,
            Text = text,
            FillColor = fillColor,
            FontColor = fontColor,
            BorderColor = borderColor,
            BorderWidth = borderWidth,
            CornerRadius = cornerRadius,
            FontSize = fontSize,
            FontName = fontName,
            Bold = bold,
            HorizontalAlign = horizontalAlign,
            VerticalAlign = verticalAlign,
            Opacity = opacity,
            Visible = visible
        };
        return RunJson(() => _bridge.UpsertWidgets(
            documentId,
            ParseGuid(packageId, "packageId"),
            ParseOptionalGuid(diagramId, "diagramId"),
            new[] { spec },
            selectCreated: true));
    }

    [McpServerTool(Name = "update_widget")]
    [Description("Updates an existing widget's position, size, text, name, visibility, or visual styling on an Axure RP page or panel state. Only non-null parameters are modified.")]
    public string UpdateWidget(
        [Description("Page or component packageId owning the widget.")] string packageId,
        [Description("Target widget id from get_page / get_selection.")] string widgetId,
        [Description("New X coordinate.")] double? x = null,
        [Description("New Y coordinate.")] double? y = null,
        [Description("New width.")] double? width = null,
        [Description("New height.")] double? height = null,
        [Description("New widget layer name.")] string? name = null,
        [Description("New text content.")] string? text = null,
        [Description("New fill color (#RRGGBB, #RRGGBBAA, or 'transparent').")] string? fillColor = null,
        [Description("New text/font color (#RRGGBB).")] string? fontColor = null,
        [Description("New border color (#RRGGBB or 'transparent').")] string? borderColor = null,
        [Description("New border width.")] double? borderWidth = null,
        [Description("New corner radius.")] double? cornerRadius = null,
        [Description("New font size.")] double? fontSize = null,
        [Description("New font family name.")] string? fontName = null,
        [Description("Bold text.")] bool? bold = null,
        [Description("Horizontal text alignment: left, center, right.")] string? horizontalAlign = null,
        [Description("Vertical text alignment: top, middle, bottom.")] string? verticalAlign = null,
        [Description("Opacity from 0.0 to 1.0.")] double? opacity = null,
        [Description("Visibility flag.")] bool? visible = null,
        [Description("Disabled state flag.")] bool? disabled = null,
        [Description("Locked on canvas flag.")] bool? locked = null,
        [Description("Optional sub-diagram id when widget lives inside a Dynamic Panel state.")] string? diagramId = null,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
    {
        var spec = new WidgetSpec
        {
            Id = widgetId,
            X = x,
            Y = y,
            Width = width,
            Height = height,
            Name = name,
            Text = text,
            FillColor = fillColor,
            FontColor = fontColor,
            BorderColor = borderColor,
            BorderWidth = borderWidth,
            CornerRadius = cornerRadius,
            FontSize = fontSize,
            FontName = fontName,
            Bold = bold,
            HorizontalAlign = horizontalAlign,
            VerticalAlign = verticalAlign,
            Opacity = opacity,
            Visible = visible,
            Disabled = disabled,
            Locked = locked
        };
        return RunJson(() => _bridge.UpsertWidgets(
            documentId,
            ParseGuid(packageId, "packageId"),
            ParseOptionalGuid(diagramId, "diagramId"),
            new[] { spec },
            selectCreated: false));
    }

    [McpServerTool(Name = "batch_upsert_widgets")]
    [Description("High-speed atomic batch creation and/or update of multiple widgets on a page or panel state in a single UI transaction. Omit 'id' on an item to create a new widget; provide 'id' to update an existing widget. Ideal for generating complete screens or layouts in one call.")]
    public string BatchUpsertWidgets(
        [Description("Page or component packageId.")] string packageId,
        [Description("Array of widget specifications (type, id, name, text, x, y, width, height, fillColor, fontColor, borderColor, borderWidth, cornerRadius, fontSize, fontName, fontWeight, bold, italic, underline, opacity, horizontalAlign, verticalAlign, paddingLeft/Top/Right/Bottom, visible, disabled, locked).")] WidgetSpec[] widgets,
        [Description("Optional sub-diagram id when targeting a Dynamic Panel state.")] string? diagramId = null,
        [Description("Select newly created widgets on canvas after batch completes.")] bool selectCreated = true,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
    {
        if (widgets == null || widgets.Length == 0)
        {
            throw new McpException("'widgets' array must contain at least one widget specification.");
        }
        return RunJson(() => _bridge.UpsertWidgets(
            documentId,
            ParseGuid(packageId, "packageId"),
            ParseOptionalGuid(diagramId, "diagramId"),
            widgets,
            selectCreated));
    }

    [McpServerTool(Name = "delete_widgets")]
    [Description("Deletes one or more widgets from a page, component, or dynamic panel state (supports Undo when on the active canvas).")]
    public string DeleteWidgets(
        [Description("Page or component packageId.")] string packageId,
        [Description("Array of widget GUIDs to delete.")] string[] widgetIds,
        [Description("Optional sub-diagram id when deleting inside a Dynamic Panel state.")] string? diagramId = null,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
    {
        var ids = (widgetIds ?? Array.Empty<string>()).Select(id => ParseGuid(id, "widgetIds")).ToList();
        return RunJson(() => _bridge.DeleteWidgets(
            documentId,
            ParseGuid(packageId, "packageId"),
            ParseOptionalGuid(diagramId, "diagramId"),
            ids));
    }

    [McpServerTool(Name = "select_widgets")]
    [Description("Selects specific widgets on the live Axure RP canvas editor (pass an empty widgetIds array to clear selection).")]
    public string SelectWidgets(
        [Description("Page or component packageId.")] string packageId,
        [Description("Array of widget GUIDs to select.")] string[] widgetIds,
        [Description("Automatically switch canvas to packageId if not currently open.")] bool openPageFirst = true,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
    {
        var ids = (widgetIds ?? Array.Empty<string>()).Select(id => ParseGuid(id, "widgetIds")).ToList();
        return RunJson(() => _bridge.SelectWidgets(documentId, ParseGuid(packageId, "packageId"), ids, openPageFirst));
    }

    [McpServerTool(Name = "add_interaction")]
    [Description("Adds a native Axure interaction (e.g. OnClick -> Open Link to another page or URL) on a widget or page.")]
    public string AddInteraction(
        [Description("Page or component packageId.")] string packageId,
        [Description("Widget id (or rdoId/widgetId path), or omit/null for page-level interaction (e.g. OnLoad).")] string? widgetPath = null,
        [Description("Trigger event name, e.g. OnClick, OnDoubleClick, OnMouseOver, OnTextChange, OnFocus, OnLostFocus, OnLoad.")] string eventType = "OnClick",
        [Description("Action kind: 'open_page' (link to another Axure page), 'open_url' (external URL), 'reload_page', or 'navigate_back'.")] string actionKind = "open_page",
        [Description("Target pageId GUID from get_sitemap when actionKind is 'open_page'.")] string? targetPageId = null,
        [Description("External URL string when actionKind is 'open_url'.")] string? externalUrl = null,
        [Description("Window target: 'current', 'new', 'popup', or 'parent'.")] string windowTarget = "current",
        [Description("Optional Case label/description (defaults to 'Case 1').")] string? caseName = null,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.AddLinkInteraction(
            documentId,
            ParseGuid(packageId, "packageId"),
            widgetPath,
            eventType,
            actionKind,
            targetPageId,
            externalUrl,
            windowTarget,
            caseName));

    [McpServerTool(Name = "clear_interactions")]
    [Description("Removes all interactions attached to a widget (or page-level interactions when widgetPath is omitted).")]
    public string ClearInteractions(
        [Description("Page or component packageId.")] string packageId,
        [Description("Widget id, or omit for page-level interactions.")] string? widgetPath = null,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.ClearInteractions(documentId, ParseGuid(packageId, "packageId"), widgetPath));

    [McpServerTool(Name = "set_note")]
    [Description("Sets or updates a page note or widget annotation/specification note in Axure RP.")]
    public string SetNote(
        [Description("Page or component packageId.")] string packageId,
        [Description("Note/specification text to write (pass empty string to clear).")] string text,
        [Description("Widget id for widget-level note, or omit/null for page-level note.")] string? widgetId = null,
        [Description("Optional note field name from get_annotations (defaults to the first configured field, e.g. 'Note').")] string? fieldName = null,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.SetNote(documentId, ParseGuid(packageId, "packageId"), widgetId, fieldName, text));

    [McpServerTool(Name = "undo_redo")]
    [Description("Triggers Undo or Redo in the Axure RP document editor.")]
    public string UndoRedo(
        [Description("Set false for Undo, true for Redo.")] bool redo = false,
        [Description("Number of steps (1-20).")] int steps = 1,
        [Description("Document id from list_documents, or 'active'.")] string documentId = "active")
        => RunJson(() => _bridge.UndoOrRedo(documentId, redo, steps));
}
