using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AxureWriteMcp;

public sealed class WidgetSpec
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("type")] public string? Type { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
    [JsonPropertyName("text")] public string? Text { get; set; }
    [JsonPropertyName("x")] public double? X { get; set; }
    [JsonPropertyName("y")] public double? Y { get; set; }
    [JsonPropertyName("width")] public double? Width { get; set; }
    [JsonPropertyName("height")] public double? Height { get; set; }
    [JsonPropertyName("fillColor")] public string? FillColor { get; set; }
    [JsonPropertyName("fontColor")] public string? FontColor { get; set; }
    [JsonPropertyName("borderColor")] public string? BorderColor { get; set; }
    [JsonPropertyName("borderWidth")] public double? BorderWidth { get; set; }
    [JsonPropertyName("cornerRadius")] public double? CornerRadius { get; set; }
    [JsonPropertyName("fontSize")] public double? FontSize { get; set; }
    [JsonPropertyName("fontName")] public string? FontName { get; set; }
    [JsonPropertyName("fontWeight")] public int? FontWeight { get; set; }
    [JsonPropertyName("bold")] public bool? Bold { get; set; }
    [JsonPropertyName("italic")] public bool? Italic { get; set; }
    [JsonPropertyName("underline")] public bool? Underline { get; set; }
    [JsonPropertyName("opacity")] public double? Opacity { get; set; }
    [JsonPropertyName("horizontalAlign")] public string? HorizontalAlign { get; set; }
    [JsonPropertyName("verticalAlign")] public string? VerticalAlign { get; set; }
    [JsonPropertyName("paddingLeft")] public double? PaddingLeft { get; set; }
    [JsonPropertyName("paddingTop")] public double? PaddingTop { get; set; }
    [JsonPropertyName("paddingRight")] public double? PaddingRight { get; set; }
    [JsonPropertyName("paddingBottom")] public double? PaddingBottom { get; set; }
    [JsonPropertyName("visible")] public bool? Visible { get; set; }
    [JsonPropertyName("disabled")] public bool? Disabled { get; set; }
    [JsonPropertyName("locked")] public bool? Locked { get; set; }
}

/// <summary>
/// Cross-platform (macOS Client.Mac.dll + Windows Client.Win.dll) reflection bridge.
/// Anchors exclusively on unobfuscated Axure.McpServer / Axure.DocumentModel types and unique structural signatures,
/// avoiding hardcoded obfuscated symbol names so a single compiled DLL is reusable across OSes and builds.
/// </summary>
public sealed class AxureBridge
{
    private const BindingFlags AllFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    private const BindingFlags InstFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    public Assembly AxureAssembly { get; }
    public Type? DocDirectoryInterfaceType { get; }
    public object? DocDirectoryInstance { get; }
    public Type? OfficialRpMcpToolsType { get; }

    // Unobfuscated anchor types & methods
    private readonly Type _inProcDirType;
    private readonly MethodInfo _resolveServiceMethod;
    private readonly MethodInfo _openClientsMethod;
    private readonly Type _docToolSvcType;
    private readonly FieldInfo _clientField;
    private readonly MethodInfo _loadFragmentMethod;
    private readonly MethodInfo _resolveDiagramMethod;
    private readonly MethodInfo _resolveWidgetMethod;
    private readonly MethodInfo _findWidgetMethod;
    private readonly Type _widgetTreeMapperType;
    private readonly ConstructorInfo _widgetTreeMapperCtor;
    private readonly MethodInfo _mapSingleWidgetMethod;

    // UI Dispatcher
    private readonly MethodInfo _uiServiceGetter;
    private readonly MethodInfo _invokeUiActionMethod;
    private readonly Type _axActionDelegateType;

    // Core Model Types (discovered dynamically from signatures)
    private readonly Type _iClientType;
    private readonly Type _designDocType;
    private readonly Type _persistableDocType;
    private readonly Type _persistableObjType;
    private readonly Type _packageObjType;
    private readonly Type _pageFragmentType;
    private readonly Type _pageType;
    private readonly Type _folderType;
    private readonly Type _diagramType;
    private readonly Type _diagramObjType;
    private readonly Type _pointType;
    private readonly Type _sizeType;
    private readonly Type _rectType;
    private readonly Type _colorType;
    private readonly Type _solidFillType;
    private readonly Type _shapeEnumType;
    private readonly Type _vecLegacyEnumType;
    private readonly Type? _boolOverrideEnumType;
    private readonly Type? _stringAlignEnumType;
    private readonly Type _ixMapType;
    private readonly Type _treeMapType;
    private readonly Type _nodeType;
    private readonly Type _ixEventType;
    private readonly Type _ixEventEnumType;
    private readonly Type _ixCaseType;
    private readonly Type _ixLinkWindowActionType;
    private readonly Type _ixTargetType;
    private readonly Type _linkTypeEnum;
    private readonly Type _ixTargetTypeEnum;
    private readonly Type _annotationType;
    private readonly Type _attributedStringType;

    // Signature-discovered structural methods
    private readonly MethodInfo _registerPackageInfoMethod; // (Guid, string, string) -> PackageInfo on PersistableDocument
    private readonly MethodInfo _treeInsertNodeMethod;      // (Node, Node, int, object) -> Node on TreeMap
    private readonly MethodInfo _treeNodeByGuidMethod;      // (Guid) -> Node on TreeMap
    private readonly MethodInfo _treeRenameNodeMethod;      // (Node, string) -> void on TreeMap
    private readonly MethodInfo _treeRemoveNodeMethod;      // (Node) -> void on TreeMap
    private readonly MethodInfo _ixGetOrAddEventNodeMethod; // (IxEventType) -> Node on IxTreeMap (has G6gg inside)
    private MethodInfo? _uniqueIdGetter;                    // () -> Guid on PersistableObject (lazy-verified)

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false
    };

    private sealed class ActionRunner
    {
        private readonly Action _work;
        public ActionRunner(Action work) => _work = work;
        public void Invoke() => _work();
    }

    private AxureBridge(Assembly axAsm)
    {
        AxureAssembly = axAsm;

        _inProcDirType = RequireType(axAsm, "Axure.McpServer.InProcDocumentDirectory");
        DocDirectoryInterfaceType = axAsm.GetType("Axure.McpServer.IDocumentDirectory");
        OfficialRpMcpToolsType = axAsm.GetType("Axure.McpServer.Tools.RpMcpTools");
        DocDirectoryInstance = Activator.CreateInstance(_inProcDirType);

        _resolveServiceMethod = _inProcDirType.GetMethod("ResolveService", InstFlags)
            ?? throw new InvalidOperationException("ResolveService not found on InProcDocumentDirectory.");
        _openClientsMethod = _inProcDirType.GetMethod("OpenClients", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)
            ?? throw new InvalidOperationException("OpenClients not found on InProcDocumentDirectory.");

        _docToolSvcType = RequireType(axAsm, "Axure.McpServer.DocumentToolService");
        _clientField = _docToolSvcType.GetField("_Client", InstFlags)
            ?? throw new InvalidOperationException("_Client field not found on DocumentToolService.");
        _loadFragmentMethod = _docToolSvcType.GetMethod("LoadFragment", InstFlags)
            ?? throw new InvalidOperationException("LoadFragment not found.");
        _resolveDiagramMethod = _docToolSvcType.GetMethod("ResolveDiagram", AllFlags)
            ?? throw new InvalidOperationException("ResolveDiagram not found.");
        _resolveWidgetMethod = _docToolSvcType.GetMethod("ResolveWidget", AllFlags)
            ?? throw new InvalidOperationException("ResolveWidget not found.");
        _findWidgetMethod = _docToolSvcType.GetMethod("FindWidget", AllFlags)
            ?? throw new InvalidOperationException("FindWidget not found.");

        _widgetTreeMapperType = RequireType(axAsm, "Axure.McpServer.Mapping.WidgetTreeMapper");
        var mapperOptsType = RequireType(axAsm, "Axure.McpServer.Mapping.WidgetTreeMapperOptions");
        _widgetTreeMapperCtor = _widgetTreeMapperType.GetConstructor(new[] { typeof(Guid), mapperOptsType })
            ?? throw new InvalidOperationException("WidgetTreeMapper ctor not found.");
        _mapSingleWidgetMethod = _widgetTreeMapperType.GetMethod("MapSingle", InstFlags)
            ?? throw new InvalidOperationException("WidgetTreeMapper.MapSingle not found.");

        var sitemapMapperType = RequireType(axAsm, "Axure.McpServer.Mapping.SitemapMapper");
        var ixMapperType = RequireType(axAsm, "Axure.McpServer.Mapping.InteractionMapper");
        var annMapperType = RequireType(axAsm, "Axure.McpServer.Mapping.AnnotationMapper");

        // UI Dispatcher discovery (interface with InvokeUiAction + static 0-arg getter returning that interface)
        Type? uiSvcIface = null;
        MethodInfo? invokeUi = null;
        foreach (var t in SafeGetTypes(axAsm))
        {
            if (t.IsInterface)
            {
                var m = t.GetMethod("InvokeUiAction");
                if (m != null && m.GetParameters().Length >= 1)
                {
                    uiSvcIface = t;
                    invokeUi = m;
                    break;
                }
            }
        }
        if (uiSvcIface == null || invokeUi == null)
        {
            throw new InvalidOperationException("Could not locate IPlatformServices.InvokeUiAction.");
        }

        MethodInfo? uiGetter = null;
        foreach (var t in SafeGetTypes(axAsm))
        {
            foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (m.ReturnType == uiSvcIface && m.GetParameters().Length == 0)
                {
                    uiGetter = m;
                    break;
                }
            }
            if (uiGetter != null) break;
        }
        _uiServiceGetter = uiGetter ?? throw new InvalidOperationException("Could not locate static platform service provider.");
        _invokeUiActionMethod = invokeUi;
        _axActionDelegateType = invokeUi.GetParameters()[0].ParameterType;

        // Anchor core types via McpServer signatures
        _iClientType = _clientField.FieldType;
        _designDocType = sitemapMapperType.GetMethod("MapSitemap")!.GetParameters()[0].ParameterType;
        _persistableDocType = annMapperType.GetMethod("MapFields")!.GetParameters()[0].ParameterType;
        _packageObjType = _persistableDocType.BaseType!;
        _persistableObjType = _packageObjType.BaseType!;
        _pageFragmentType = annMapperType.GetMethod("MapPageNotes")!.GetParameters()[0].ParameterType;
        _diagramType = _widgetTreeMapperType.GetMethod("Map")!.GetParameters()[0].ParameterType;
        _diagramObjType = _mapSingleWidgetMethod.GetParameters()[0].ParameterType;
        _rectType = _widgetTreeMapperType.GetMethod("MapRect")!.GetParameters()[0].ParameterType;
        _pointType = _diagramObjType.GetProperty("Location")!.PropertyType;
        _sizeType = _diagramObjType.GetProperty("Size")!.PropertyType;

        var nullableColorParam = _widgetTreeMapperType.GetMethod("ColorToHex", BindingFlags.NonPublic | BindingFlags.Static)!.GetParameters()[0].ParameterType;
        _colorType = nullableColorParam.IsGenericType ? nullableColorParam.GetGenericArguments()[0] : nullableColorParam;
        _solidFillType = _diagramObjType.GetProperty("ForeGroundFill")!.PropertyType;

        var vecShapeType = RequireType(axAsm, "Axure.DocumentModel.Objects.VectorShape");
        var vecCtorParams = vecShapeType.GetConstructors().First(c => c.GetParameters().Length == 5).GetParameters();
        _shapeEnumType = vecCtorParams[1].ParameterType;
        _vecLegacyEnumType = vecCtorParams[3].ParameterType;

        var myStyleType = _diagramObjType.GetProperty("MyStyle")!.PropertyType;
        _boolOverrideEnumType = myStyleType.GetProperty("Bold")?.PropertyType;
        _stringAlignEnumType = myStyleType.GetProperty("HorizontalAlignment")?.PropertyType;

        var rdoType = RequireType(axAsm, "Axure.DocumentModel.Objects.ReferenceDiagramObject");
        var masterType = rdoType.GetProperty("ReferredMaster", AllFlags)?.PropertyType;
        var cacheSvcType = _iClientType.GetProperty("CacheService")!.PropertyType;

        _pageType = SafeGetTypes(axAsm).FirstOrDefault(t =>
            !t.IsAbstract &&
            _pageFragmentType.IsAssignableFrom(t) &&
            t != _pageFragmentType &&
            t != masterType &&
            t.GetConstructor(new[] { _persistableDocType, cacheSvcType }) != null)
            ?? throw new InvalidOperationException("Could not locate concrete Page class.");

        _folderType = SafeGetTypes(axAsm).FirstOrDefault(t =>
            !t.IsAbstract &&
            t.GetProperty("FolderId") != null &&
            t.GetConstructor(new[] { _packageObjType, typeof(string) }) != null)
            ?? throw new InvalidOperationException("Could not locate Sitemap Folder class.");

        _ixMapType = ixMapperType.GetMethod("Map")!.GetParameters()[0].ParameterType;
        _treeMapType = _ixMapType.BaseType!;
        _nodeType = _treeMapType.GetProperty("Tree")!.PropertyType.BaseType!;

        _ixEventType = RequireType(axAsm, "Axure.DocumentModel.Interaction.IxEvent");
        _ixEventEnumType = _ixEventType.GetProperty("EventType")!.PropertyType;
        _ixCaseType = RequireType(axAsm, "Axure.DocumentModel.Interaction.IxCase");
        _ixLinkWindowActionType = RequireType(axAsm, "Axure.DocumentModel.Interaction.IxLinkWindowAction");
        _ixTargetType = RequireType(axAsm, "Axure.DocumentModel.Interaction.IxTarget");
        _linkTypeEnum = _ixLinkWindowActionType.GetProperty("CurrentLinkType")!.PropertyType;
        _ixTargetTypeEnum = _ixTargetType.GetProperty("TargetType")!.PropertyType;

        _annotationType = annMapperType.GetMethod("MapAnnotation", BindingFlags.NonPublic | BindingFlags.Static)!.GetParameters()[0].ParameterType;
        _attributedStringType = RequireType(axAsm, "Axure.DocumentModel.Objects.TextRectObject").GetProperty("AttributedString")!.PropertyType;

        // Structural signature bindings
        _registerPackageInfoMethod = _persistableDocType.GetMethods(InstFlags)
            .First(m =>
            {
                var ps = m.GetParameters();
                return ps.Length == 3 && ps[0].ParameterType == typeof(Guid) && ps[1].ParameterType == typeof(string) && ps[2].ParameterType == typeof(string);
            });

        _treeInsertNodeMethod = _treeMapType.GetMethods(InstFlags)
            .First(m =>
            {
                var ps = m.GetParameters();
                return m.ReturnType == _nodeType && ps.Length == 4 &&
                       ps[0].ParameterType == _nodeType && ps[1].ParameterType == _nodeType &&
                       ps[2].ParameterType == typeof(int) && ps[3].ParameterType == typeof(object);
            });

        _treeNodeByGuidMethod = _treeMapType.GetMethods(InstFlags)
            .First(m =>
            {
                var ps = m.GetParameters();
                return m.ReturnType == _nodeType && ps.Length == 1 && ps[0].ParameterType == typeof(Guid);
            });

        _treeRenameNodeMethod = _treeMapType.GetMethods(InstFlags)
            .First(m =>
            {
                var ps = m.GetParameters();
                return m.ReturnType == typeof(void) && ps.Length == 2 && ps[0].ParameterType == _nodeType && ps[1].ParameterType == typeof(string);
            });

        _treeRemoveNodeMethod = _treeMapType.GetMethods(InstFlags)
            .First(m =>
            {
                var ps = m.GetParameters();
                return m.IsVirtual && m.ReturnType == typeof(void) && ps.Length == 1 && ps[0].ParameterType == _nodeType;
            });

        // On IxTreeMap, find any (IxEventType) -> Node lookup method; if missing at call time, we insert new IxEvent directly
        _ixGetOrAddEventNodeMethod = _ixMapType.GetMethods(InstFlags)
            .First(m => m.ReturnType == _nodeType && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == _ixEventEnumType);
    }

    public static AxureBridge? TryCreate()
    {
        var asms = AppDomain.CurrentDomain.GetAssemblies();
        foreach (var asm in asms)
        {
            try
            {
                var dirType = asm.GetType("Axure.McpServer.InProcDocumentDirectory");
                var vecType = asm.GetType("Axure.DocumentModel.Objects.VectorShape");
                if (dirType != null && vecType != null)
                {
                    PluginHost.Log($"Found target assembly: {asm.FullName}");
                    return new AxureBridge(asm);
                }
            }
            catch (Exception ex)
            {
                PluginHost.Log($"AxureBridge initialization error: {ex.GetType().Name}");
                throw;
            }
        }
        PluginHost.Log("Axure client assembly is not loaded yet.");
        return null;
    }

    private static Type RequireType(Assembly asm, string fullName)
        => asm.GetType(fullName) ?? throw new InvalidOperationException($"Required type '{fullName}' not found in {asm.GetName().Name}.");

    private static IEnumerable<Type> SafeGetTypes(Assembly asm)
    {
        try
        {
            return asm.GetTypes();
        }
        catch (ReflectionTypeLoadException ex)
        {
            return ex.Types.Where(t => t != null)!;
        }
    }

    public bool IsUiReady()
    {
        var uiSvc = _uiServiceGetter.Invoke(null, null);
        if (uiSvc == null) return false;
        return OnUi(() => true);
    }

    public T OnUi<T>(Func<T> func)
    {
        var uiSvc = _uiServiceGetter.Invoke(null, null)
            ?? throw new InvalidOperationException("Axure UI platform service is not ready.");

        T result = default!;
        Exception? captured = null;
        var runner = new ActionRunner(() =>
        {
            try
            {
                result = func();
            }
            catch (Exception ex)
            {
                captured = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
            }
        });

        var del = Delegate.CreateDelegate(_axActionDelegateType, runner, nameof(ActionRunner.Invoke));
        var invokeParams = _invokeUiActionMethod.GetParameters();
        var args = invokeParams.Length == 1 ? new object?[] { del } : new object?[] { del, true };
        _invokeUiActionMethod.Invoke(uiSvc, args);

        if (captured != null)
        {
            throw new InvalidOperationException(captured.Message, captured);
        }
        return result;
    }

    private (object docToolService, string resolvedDocId, object client) ResolveDocAndClient(string documentId)
    {
        var docIdArg = string.IsNullOrWhiteSpace(documentId) ? "active" : documentId;
        var tupleObj = _resolveServiceMethod.Invoke(DocDirectoryInstance, new object?[] { docIdArg })!;
        var tupleType = tupleObj.GetType();
        var svc = tupleType.GetField("Item1")!.GetValue(tupleObj)!;
        var resDocId = (string)tupleType.GetField("Item2")!.GetValue(tupleObj)!;
        var client = _clientField.GetValue(svc)!;
        return (svc, resDocId, client);
    }

    private object LoadFragment(object docToolService, Guid packageId)
        => _loadFragmentMethod.Invoke(docToolService, new object?[] { packageId })!;

    private object ResolveDiagram(object fragment, Guid? diagramId)
        => _resolveDiagramMethod.Invoke(null, new object?[] { fragment, diagramId })!;

    private object ResolveWidget(object fragment, string widgetPath, Guid? diagramId)
        => _resolveWidgetMethod.Invoke(null, new object?[] { fragment, widgetPath, diagramId })!;

    private Guid GetUniqueId(object persistableObj, object? sampleFragment = null)
    {
        if (_uniqueIdGetter == null)
        {
            var candidates = _persistableObjType.GetMethods(InstFlags)
                .Where(m => m.ReturnType == typeof(Guid) && m.GetParameters().Length == 0)
                .ToList();

            if (candidates.Count == 1)
            {
                _uniqueIdGetter = candidates[0];
            }
            else if (sampleFragment != null)
            {
                var btnType = RequireType(AxureAssembly, "Axure.DocumentModel.Objects.Button");
                var probe = Activator.CreateInstance(btnType, sampleFragment)!;
                var pkgId = (Guid)GetProp(sampleFragment, "PackageId")!;
                _uniqueIdGetter = candidates.FirstOrDefault(m =>
                {
                    var g = (Guid)m.Invoke(probe, null)!;
                    return g != Guid.Empty && g != pkgId;
                }) ?? candidates.First();
            }
            else
            {
                _uniqueIdGetter = candidates.First();
            }
        }
        return (Guid)_uniqueIdGetter.Invoke(persistableObj, null)!;
    }

    private void SavePackageToCurrentFile(object currentFile, object packageObj)
    {
        var savePkgMethod = currentFile.GetType().GetMethods(InstFlags)
            .FirstOrDefault(m =>
            {
                var ps = m.GetParameters();
                return m.ReturnType == typeof(void) && ps.Length == 2 &&
                       ps[0].ParameterType == _packageObjType && ps[1].ParameterType == typeof(Stream);
            });
        savePkgMethod?.Invoke(currentFile, new object?[] { packageObj, null });
    }

    private void NotifyCanvasAndDirty(object client, object fragment)
    {
        var outerObj = GetProp(client, "OuterObject");
        bool isCurrentOuter = ReferenceEquals(outerObj, fragment) ||
                              (outerObj != null && _packageObjType.IsInstanceOfType(outerObj) &&
                               Equals(GetProp(outerObj, "PackageId"), GetProp(fragment, "PackageId")));

        if (isCurrentOuter)
        {
            InvokeIfExists(client, "DoCurrentPackageDirty");
            var editor = GetProp(client, "DiagramEditor");
            if (editor != null)
            {
                InvokeIfExists(editor, "UpdateEditors");
            }
            InvokeIfExists(client, "RefreshOuterObject");
        }
        else
        {
            var curFile = GetProp(client, "CurrentFile");
            if (curFile != null)
            {
                SavePackageToCurrentFile(curFile, fragment);
            }
            InvokeIfExists(client, "TouchDocument");
        }
    }

    // ==================== 1. DOCUMENT & PAGE OPERATIONS ====================

    public object CreateNewDocument(bool openNewWindow)
    {
        return OnUi(() =>
        {
            // Dismiss Start/Welcome dialog if visible (cross-platform via unobfuscated HideStartDialog on IDialogs)
            try
            {
                var dialogsIface = SafeGetTypes(AxureAssembly).FirstOrDefault(t => t.IsInterface && t.GetMethod("HideStartDialog") != null);
                if (dialogsIface != null)
                {
                    var dialogsGetter = SafeGetTypes(AxureAssembly)
                        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
                        .FirstOrDefault(m => m.ReturnType == dialogsIface && m.GetParameters().Length == 0);
                    var dialogsObj = dialogsGetter?.Invoke(null, null);
                    dialogsIface.GetMethod("HideStartDialog")?.Invoke(dialogsObj, null);
                }
            }
            catch (Exception ex)
            {
                PluginHost.Log($"Could not hide the start dialog: {ex.GetType().Name}");
            }

            var docTypeEnum = _persistableDocType.GetProperty("DocumentType")!.PropertyType;
            var rpDocType = Enum.ToObject(docTypeEnum, 0);

            var clients = ((IEnumerable)_openClientsMethod.Invoke(null, null)!).Cast<object>().ToList();
            var nsDocCtrlType = AxureAssembly.GetType("MCocoa.NSDocumentController");
            var mxDocCtrlType = AxureAssembly.GetType("Axure.Client.Mac.MXDocumentController");

            if (nsDocCtrlType != null && mxDocCtrlType != null && (clients.Count == 0 || openNewWindow))
            {
                var sharedCtrl = nsDocCtrlType.GetMethod("sharedDocumentController", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, null)!;
                object mxCtrl = mxDocCtrlType.IsInstanceOfType(sharedCtrl)
                    ? sharedCtrl
                    : sharedCtrl.GetType()
                        .GetMethods(InstFlags)
                        .First(m => m.Name == "To" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0)
                        .MakeGenericMethod(mxDocCtrlType)
                        .Invoke(sharedCtrl, null)!;

                var mxNewDoc = mxDocCtrlType.GetMethod("NewDocument", new[] { docTypeEnum, typeof(bool) })
                               ?? _iClientType.GetMethod("NewDocument")!;
                var mxArgs = mxNewDoc.GetParameters().Length == 2 ? new object?[] { rpDocType, false } : new object?[] { rpDocType };
                mxNewDoc.Invoke(mxCtrl, mxArgs);

                clients = ((IEnumerable)_openClientsMethod.Invoke(null, null)!).Cast<object>().ToList();
                var macClient = clients.LastOrDefault()
                    ?? throw new InvalidOperationException("Failed to create new Axure document window via MXDocumentController.");
                var docIdMethodMac = _inProcDirType.GetMethod("DocumentIdFor", BindingFlags.Public | BindingFlags.Static)!;
                var macDocId = (string)docIdMethodMac.Invoke(null, new[] { macClient })!;
                return new
                {
                    documentId = macDocId,
                    status = "created"
                };
            }

            var client = clients.FirstOrDefault()
                ?? throw new InvalidOperationException("No active Axure RP client window found. Please click 'New RP File' in Axure first.");

            if (openNewWindow && GetProp(client, "CurrentFile") != null)
            {
                InvokeIfExists(client, "OpenNewClient", new object?[] { null });
                clients = ((IEnumerable)_openClientsMethod.Invoke(null, null)!).Cast<object>().ToList();
                client = clients.Last();
            }

            var newDocMethod = _iClientType.GetMethod("NewDocument")!;
            var pars = newDocMethod.GetParameters();
            var args = pars.Length == 2 ? new object?[] { rpDocType, false } : new object?[] { rpDocType };
            newDocMethod.Invoke(client, args);

            var docIdMethod = _inProcDirType.GetMethod("DocumentIdFor", BindingFlags.Public | BindingFlags.Static)!;
            var docId = (string)docIdMethod.Invoke(null, new[] { client })!;
            return new
            {
                documentId = docId,
                status = "created"
            };
        });
    }

    public object SaveDocument(string documentId, string? saveAsPath)
    {
        return OnUi(() =>
        {
            var (_, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var curFile = GetProp(client, "CurrentFile")
                ?? throw new InvalidOperationException("Current client has no open file.");

            InvokeMethod(client, "CommitOuterObject", false);
            InvokeIfExists(client, "FlushSavingBuffer");

            // Locate FileName getter on DocumentFile via DocumentInfoDto from ListDocuments
            var listDocsMethod = _inProcDirType.GetMethod("ListDocuments")!;
            var docs = ((IEnumerable)listDocsMethod.Invoke(DocDirectoryInstance, null)!).Cast<object>().ToList();
            var docInfo = docs.FirstOrDefault(d => (string?)GetProp(d, "DocumentId") == resolvedDocId);
            var existingPath = (string?)GetProp(docInfo!, "FilePath");

            string finalPath;
            if (!string.IsNullOrWhiteSpace(saveAsPath))
            {
                finalPath = Path.GetFullPath(saveAsPath);
                if (!finalPath.EndsWith(".rp", StringComparison.OrdinalIgnoreCase))
                {
                    finalPath += ".rp";
                }
                Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);

                // Find SaveAs method on DocumentFile: bool Method(string path, out string errorMsg)
                var saveAsMethod = curFile.GetType().GetMethods(InstFlags)
                    .FirstOrDefault(m =>
                    {
                        var ps = m.GetParameters();
                        return m.ReturnType == typeof(bool) && ps.Length == 2 &&
                               ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(string).MakeByRefType();
                    }) ?? throw new InvalidOperationException("SaveAs method not found on DocumentFile.");

                var invokeArgs = new object?[] { finalPath, null };
                bool ok = (bool)saveAsMethod.Invoke(curFile, invokeArgs)!;
                if (!ok)
                {
                    throw new InvalidOperationException($"SaveAs failed: {invokeArgs[1] ?? "unknown error"}");
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(existingPath) || !File.Exists(existingPath))
                {
                    throw new InvalidOperationException("This document has never been saved to disk yet. Pass a 'filePath' (e.g. '/path/to/prototype.rp') to save it.");
                }
                finalPath = existingPath;
                var saveMethod = curFile.GetType().GetMethod("Save", Type.EmptyTypes)
                    ?? throw new InvalidOperationException("DocumentFile.Save() not found.");
                saveMethod.Invoke(curFile, null);
            }

            InvokeIfExists(client, "RefreshOuterObject");
            return new
            {
                documentId = resolvedDocId,
                filePath = finalPath,
                saved = true
            };
        });
    }

    public object CreatePage(string documentId, string name, string? parentId, bool isFolder, bool openOnCanvas)
    {
        return OnUi(() =>
        {
            var (_, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var doc = GetProp(client, "Document")!;
            var sitemap = GetProp(doc, "Sitemap")!;
            var rootTree = GetProp(sitemap, "Tree")!;

            object parentNode = rootTree;
            if (!string.IsNullOrWhiteSpace(parentId))
            {
                if (!Guid.TryParse(parentId, out var pGuid))
                {
                    throw new ArgumentException($"Invalid parentId GUID: '{parentId}'.");
                }
                parentNode = _treeNodeByGuidMethod.Invoke(sitemap, new object[] { pGuid })
                    ?? throw new InvalidOperationException($"Parent node '{parentId}' not found in Sitemap.");
            }

            var children = (ICollection)GetProp(parentNode, "Children")!;
            int insertIndex = children.Count;

            if (isFolder)
            {
                var folder = Activator.CreateInstance(_folderType, doc, name)!;
                var folderId = (Guid)GetProp(folder, "FolderId")!;
                var folderNode = _treeInsertNodeMethod.Invoke(sitemap, new object?[] { null, parentNode, insertIndex, folder })!;
                _treeRenameNodeMethod.Invoke(sitemap, new object?[] { folderNode, name });
                InvokeIfExists(client, "TouchDocument");

                return (object)new
                {
                    documentId = resolvedDocId,
                    id = folderId.ToString(),
                    name,
                    type = "folder"
                };
            }

            var cacheSvc = GetProp(client, "CacheService");
            var page = Activator.CreateInstance(_pageType, doc, cacheSvc)!;
            var pageId = (Guid)GetProp(page, "PackageId")!;
            var pageTypeName = (string)GetProp(page, "TypeName")!;

            // Must register PackageInfo on DesignDocument BEFORE calling page.Name setter
            _registerPackageInfoMethod.Invoke(doc, new object?[] { pageId, pageTypeName, name });
            SetProp(page, "Name", name);

            var curFile = GetProp(client, "CurrentFile")!;
            SavePackageToCurrentFile(curFile, page);

            var node = _treeInsertNodeMethod.Invoke(sitemap, new object?[] { null, parentNode, insertIndex, pageId })!;
            _treeRenameNodeMethod.Invoke(sitemap, new object?[] { node, name });
            InvokeIfExists(client, "TouchDocument");

            if (openOnCanvas)
            {
                InvokeMethod(client, "OpenOuterObject", pageId, Guid.Empty, false);
                InvokeIfExists(client, "RefreshOuterObject");
            }

            return new
            {
                documentId = resolvedDocId,
                pageId = pageId.ToString(),
                name,
                type = "page",
                openedOnCanvas = openOnCanvas
            };
        });
    }

    public object RenamePage(string documentId, Guid nodeOrPageId, string newName)
    {
        return OnUi(() =>
        {
            var (_, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var doc = GetProp(client, "Document")!;
            var sitemap = GetProp(doc, "Sitemap")!;
            var node = _treeNodeByGuidMethod.Invoke(sitemap, new object[] { nodeOrPageId })
                ?? throw new InvalidOperationException($"Page or folder '{nodeOrPageId}' not found in Sitemap.");

            _treeRenameNodeMethod.Invoke(sitemap, new object?[] { node, newName });
            InvokeIfExists(client, "TouchDocument");
            InvokeIfExists(client, "RefreshOuterObject");

            return new
            {
                documentId = resolvedDocId,
                id = nodeOrPageId.ToString(),
                name = newName
            };
        });
    }

    public object DeletePage(string documentId, Guid nodeOrPageId)
    {
        return OnUi(() =>
        {
            var (_, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var doc = GetProp(client, "Document")!;
            var sitemap = GetProp(doc, "Sitemap")!;
            var node = _treeNodeByGuidMethod.Invoke(sitemap, new object[] { nodeOrPageId })
                ?? throw new InvalidOperationException($"Page or folder '{nodeOrPageId}' not found in Sitemap.");

            _treeRemoveNodeMethod.Invoke(sitemap, new[] { node });
            InvokeIfExists(client, "TouchDocument");

            return new
            {
                documentId = resolvedDocId,
                deletedId = nodeOrPageId.ToString()
            };
        });
    }

    public object OpenPage(string documentId, Guid packageId)
    {
        return OnUi(() =>
        {
            var (_, resolvedDocId, client) = ResolveDocAndClient(documentId);
            InvokeMethod(client, "OpenOuterObject", packageId, Guid.Empty, false);
            InvokeIfExists(client, "RefreshOuterObject");
            return new
            {
                documentId = resolvedDocId,
                openedPackageId = packageId.ToString()
            };
        });
    }

    // ==================== 2. WIDGET CREATION, UPDATE & DELETION ====================

    public object UpsertWidgets(string documentId, Guid packageId, Guid? diagramId, IReadOnlyList<WidgetSpec> specs, bool selectCreated)
    {
        return OnUi(() =>
        {
            var (docToolSvc, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var fragment = LoadFragment(docToolSvc, packageId);
            var targetDiagram = ResolveDiagram(fragment, diagramId);

            var outerObj = GetProp(client, "OuterObject");
            bool isLiveRootDiagram = (!diagramId.HasValue || diagramId.Value == Guid.Empty) &&
                                     outerObj != null &&
                                     _packageObjType.IsInstanceOfType(outerObj) &&
                                     Equals(GetProp(outerObj, "PackageId"), packageId);

            var editor = isLiveRootDiagram ? GetProp(client, "DiagramEditor") : null;
            MethodInfo? editorAddWidgetMethod = null;
            if (editor != null)
            {
                // Find NExl(DiagramObject, bool) -> UndoEdit on DiagramEditor
                editorAddWidgetMethod = editor.GetType().GetMethods(InstFlags)
                    .FirstOrDefault(m =>
                    {
                        var ps = m.GetParameters();
                        return ps.Length == 2 &&
                               ps[0].ParameterType == _diagramObjType &&
                               ps[1].ParameterType == typeof(bool) &&
                               m.ReturnType != typeof(bool) &&
                               m.ReturnType != typeof(void);
                    });
            }

            var mapperOpts = Activator.CreateInstance(RequireType(AxureAssembly, "Axure.McpServer.Mapping.WidgetTreeMapperOptions"))!;
            SetProp(mapperOpts, "MaxDepth", 1);
            SetProp(mapperOpts, "IncludeStyle", true);
            var widgetMapper = _widgetTreeMapperCtor.Invoke(new[] { packageId, mapperOpts });

            var results = new List<object>();
            var createdWidgets = new List<object>();

            foreach (var spec in specs)
            {
                object widget;
                bool isNew = string.IsNullOrWhiteSpace(spec.Id);

                if (isNew)
                {
                    widget = InstantiateWidget(fragment, spec);
                    ApplyWidgetSpec(widget, spec, isNew: true);

                    if (editor != null && editorAddWidgetMethod != null)
                    {
                        editorAddWidgetMethod.Invoke(editor, new object[] { widget, true });
                        // Re-apply exact coordinates after DiagramEditor insertion so offsets are never shifted
                        ApplyPositionAndSize(widget, spec, isNew: false);
                    }
                    else
                    {
                        var diagramObjects = GetProp(targetDiagram, "DiagramObjects")!;
                        var count = (int)GetProp(diagramObjects, "Count")!;
                        InvokeMethod(diagramObjects, "Insert", count, widget);
                    }
                    createdWidgets.Add(widget);
                }
                else
                {
                    if (!Guid.TryParse(spec.Id, out var wGuid))
                    {
                        throw new ArgumentException($"Invalid widget id '{spec.Id}'.");
                    }
                    widget = _findWidgetMethod.Invoke(null, new object[] { targetDiagram, wGuid })!;
                    ApplyWidgetSpec(widget, spec, isNew: false);
                }

                var mappedDto = _mapSingleWidgetMethod.Invoke(widgetMapper, new[] { widget })!;
                results.Add(mappedDto);
            }

            if (selectCreated && editor != null && createdWidgets.Count > 0)
            {
                var selection = GetProp(editor, "Selection");
                if (selection != null)
                {
                    InvokeIfExists(selection, "Clear");
                    foreach (var w in createdWidgets)
                    {
                        InvokeIfExists(selection, "Add", w);
                    }
                }
            }

            NotifyCanvasAndDirty(client, fragment);

            return new
            {
                documentId = resolvedDocId,
                packageId = packageId.ToString(),
                diagramId = diagramId?.ToString(),
                count = results.Count,
                widgets = results
            };
        });
    }

    public object DeleteWidgets(string documentId, Guid packageId, Guid? diagramId, IReadOnlyList<Guid> widgetIds)
    {
        return OnUi(() =>
        {
            var (docToolSvc, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var fragment = LoadFragment(docToolSvc, packageId);
            var targetDiagram = ResolveDiagram(fragment, diagramId);

            var targets = new List<object>();
            foreach (var id in widgetIds)
            {
                targets.Add(_findWidgetMethod.Invoke(null, new object[] { targetDiagram, id })!);
            }

            var outerObj = GetProp(client, "OuterObject");
            bool isLiveRootDiagram = (!diagramId.HasValue || diagramId.Value == Guid.Empty) &&
                                     outerObj != null &&
                                     _packageObjType.IsInstanceOfType(outerObj) &&
                                     Equals(GetProp(outerObj, "PackageId"), packageId);

            var editor = isLiveRootDiagram ? GetProp(client, "DiagramEditor") : null;
            bool deletedViaEditor = false;
            if (editor != null)
            {
                var typedList = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(_diagramObjType))!;
                foreach (var w in targets) typedList.Add(w);

                var deleteMethod = editor.GetType().GetMethod("Delete", InstFlags);
                if (deleteMethod != null && deleteMethod.GetParameters().Length == 2)
                {
                    deleteMethod.Invoke(editor, new object?[] { true, typedList });
                    deletedViaEditor = true;
                }
            }

            if (!deletedViaEditor)
            {
                foreach (var w in targets)
                {
                    InvokeMethod(targetDiagram, "Remove", w);
                }
            }

            NotifyCanvasAndDirty(client, fragment);

            return new
            {
                documentId = resolvedDocId,
                packageId = packageId.ToString(),
                deletedCount = targets.Count
            };
        });
    }

    public object SelectWidgets(string documentId, Guid packageId, IReadOnlyList<Guid> widgetIds, bool openPageFirst)
    {
        return OnUi(() =>
        {
            var (docToolSvc, resolvedDocId, client) = ResolveDocAndClient(documentId);
            if (openPageFirst)
            {
                InvokeMethod(client, "OpenOuterObject", packageId, Guid.Empty, false);
            }

            var fragment = LoadFragment(docToolSvc, packageId);
            var diagram = ResolveDiagram(fragment, null);
            var editor = GetProp(client, "DiagramEditor")
                ?? throw new InvalidOperationException("No active DiagramEditor on client. Set openPageFirst=true to open the page.");

            var selection = GetProp(editor, "Selection")!;
            InvokeMethod(selection, "Clear");
            foreach (var id in widgetIds)
            {
                var w = _findWidgetMethod.Invoke(null, new object[] { diagram, id })!;
                InvokeMethod(selection, "Add", w);
            }

            InvokeIfExists(editor, "UpdateEditors");
            InvokeIfExists(client, "RefreshOuterObject");

            return new
            {
                documentId = resolvedDocId,
                packageId = packageId.ToString(),
                selectedCount = widgetIds.Count
            };
        });
    }

    // ==================== 3. INTERACTIONS, NOTES & UNDO/REDO ====================

    public object AddLinkInteraction(
        string documentId,
        Guid packageId,
        string? widgetPath,
        string eventTypeName,
        string actionKind,
        string? targetPageId,
        string? externalUrl,
        string windowTarget,
        string? caseName)
    {
        return OnUi(() =>
        {
            var (docToolSvc, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var fragment = LoadFragment(docToolSvc, packageId);

            object targetOwner = string.IsNullOrWhiteSpace(widgetPath)
                ? fragment
                : ResolveWidget(fragment, widgetPath, null);

            var ixMap = EnsureIxMap(fragment, targetOwner);
            var evtEnumVal = ParseEnumFlexible(_ixEventEnumType, string.IsNullOrWhiteSpace(eventTypeName) ? "OnClick" : eventTypeName);

            var evtNode = _ixGetOrAddEventNodeMethod.Invoke(ixMap, new[] { evtEnumVal });
            if (evtNode == null)
            {
                var ixTree = GetProp(ixMap, "Tree")!;
                var rootChildren = (ICollection)GetProp(ixTree, "Children")!;
                var newEvt = Activator.CreateInstance(_ixEventType, fragment, evtEnumVal)!;
                SetProp(newEvt, "IxMap", ixMap);
                evtNode = _treeInsertNodeMethod.Invoke(ixMap, new object?[] { null, ixTree, rootChildren.Count, newEvt })!;
            }
            var evtChildren = (ICollection)GetProp(evtNode, "Children")!;

            var ixCase = Activator.CreateInstance(_ixCaseType, fragment)!;
            SetProp(ixCase, "IxMap", ixMap);
            SetProp(ixCase, "Description", string.IsNullOrWhiteSpace(caseName) ? $"Case {evtChildren.Count + 1}" : caseName);
            var caseNode = _treeInsertNodeMethod.Invoke(ixMap, new object?[] { null, evtNode, evtChildren.Count, ixCase })!;

            var linkTypeVal = ParseWindowTarget(windowTarget);
            var linkAction = Activator.CreateInstance(_ixLinkWindowActionType, fragment, linkTypeVal)!;
            SetProp(linkAction, "IxMap", ixMap);

            var ixTarget = Activator.CreateInstance(_ixTargetType, fragment)!;
            var normAction = (actionKind ?? "open_page").Trim().ToLowerInvariant();
            switch (normAction)
            {
                case "open_page":
                case "page":
                    if (!Guid.TryParse(targetPageId, out var tpGuid))
                    {
                        throw new ArgumentException("targetPageId (valid page GUID from get_sitemap) is required for 'open_page'.");
                    }
                    SetProp(ixTarget, "TargetType", Enum.ToObject(_ixTargetTypeEnum, 1)); // Page = 1
                    SetProp(ixTarget, "TargetPagePackageId", tpGuid);
                    break;
                case "open_url":
                case "url":
                    if (string.IsNullOrWhiteSpace(externalUrl))
                    {
                        throw new ArgumentException("externalUrl is required for 'open_url'.");
                    }
                    SetProp(ixTarget, "TargetType", Enum.ToObject(_ixTargetTypeEnum, 0)); // WebUrl = 0
                    SetProp(ixTarget, "Hyperlink", externalUrl);
                    break;
                case "reload":
                case "reload_page":
                    SetProp(ixTarget, "TargetType", Enum.ToObject(_ixTargetTypeEnum, 2)); // ReloadPage = 2
                    break;
                case "back":
                case "navigate_back":
                    SetProp(ixTarget, "TargetType", Enum.ToObject(_ixTargetTypeEnum, 3)); // BackUrl = 3
                    break;
                default:
                    throw new ArgumentException($"Unsupported actionKind '{actionKind}'. Use open_page, open_url, reload_page, or navigate_back.");
            }

            SetProp(linkAction, "Target", ixTarget);
            var caseChildren = (ICollection)GetProp(caseNode, "Children")!;
            _treeInsertNodeMethod.Invoke(ixMap, new object?[] { null, caseNode, caseChildren.Count, linkAction });

            NotifyCanvasAndDirty(client, fragment);

            return new
            {
                documentId = resolvedDocId,
                packageId = packageId.ToString(),
                widgetPath,
                eventType = evtEnumVal.ToString(),
                caseId = GetUniqueId(ixCase, fragment).ToString(),
                actionId = GetUniqueId(linkAction, fragment).ToString()
            };
        });
    }

    public object ClearInteractions(string documentId, Guid packageId, string? widgetPath)
    {
        return OnUi(() =>
        {
            var (docToolSvc, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var fragment = LoadFragment(docToolSvc, packageId);
            object targetOwner = string.IsNullOrWhiteSpace(widgetPath)
                ? fragment
                : ResolveWidget(fragment, widgetPath, null);

            var ixMap = EnsureIxMap(fragment, targetOwner);
            var tree = GetProp(ixMap, "Tree")!;
            var children = ((IEnumerable)GetProp(tree, "Children")!).Cast<object>().ToList();
            foreach (var child in children)
            {
                _treeRemoveNodeMethod.Invoke(ixMap, new[] { child });
            }

            NotifyCanvasAndDirty(client, fragment);
            return new
            {
                documentId = resolvedDocId,
                packageId = packageId.ToString(),
                widgetPath,
                clearedEvents = children.Count
            };
        });
    }

    public object SetNote(string documentId, Guid packageId, string? widgetId, string? fieldName, string noteText)
    {
        return OnUi(() =>
        {
            var (docToolSvc, resolvedDocId, client) = ResolveDocAndClient(documentId);
            var doc = GetProp(client, "Document")!;
            var fragment = LoadFragment(docToolSvc, packageId);

            // Resolve available note field names via AnnotationMapper.MapFields
            var annMapperType = RequireType(AxureAssembly, "Axure.McpServer.Mapping.AnnotationMapper");
            var fieldsDto = annMapperType.GetMethod("MapFields")!.Invoke(null, new[] { doc })!;
            bool isPageNote = string.IsNullOrWhiteSpace(widgetId);
            var fieldList = ((IEnumerable)GetProp(fieldsDto, isPageNote ? "Page" : "Widget")!).Cast<object>().ToList();

            string resolvedFieldName;
            if (!string.IsNullOrWhiteSpace(fieldName))
            {
                var match = fieldList.FirstOrDefault(f =>
                    string.Equals((string?)GetProp(f, "Name"), fieldName, StringComparison.OrdinalIgnoreCase));
                resolvedFieldName = match != null
                    ? (string)GetProp(match, "Name")!
                    : throw new ArgumentException($"Note field '{fieldName}' does not exist. Available fields: {string.Join(", ", fieldList.Select(f => GetProp(f, "Name")))}");
            }
            else
            {
                var firstField = fieldList.FirstOrDefault()
                    ?? throw new InvalidOperationException("No annotation fields are configured in this document.");
                resolvedFieldName = (string)GetProp(firstField, "Name")!;
            }

            object annotation;
            if (isPageNote)
            {
                annotation = GetProp(fragment, "Annotation") ?? EnsureAnnotationViaMethod(fragment);
                SetProp(fragment, "Annotation", annotation);
            }
            else
            {
                if (!Guid.TryParse(widgetId, out var wGuid))
                {
                    throw new ArgumentException($"Invalid widgetId '{widgetId}'.");
                }
                var diagram = ResolveDiagram(fragment, null);
                var widget = _findWidgetMethod.Invoke(null, new object[] { diagram, wGuid })!;
                annotation = EnsureAnnotationViaMethod(widget);
            }

            // Build a valid Axure AttributedString using TextRectObject's own Text setter
            var vecType = RequireType(AxureAssembly, "Axure.DocumentModel.Objects.VectorShape");
            var tempShape = Activator.CreateInstance(vecType, fragment, Enum.ToObject(_shapeEnumType, 0), "", Enum.ToObject(_vecLegacyEnumType, 0), false)!;
            SetProp(tempShape, "Text", noteText ?? string.Empty);
            var attrStr = GetProp(tempShape, "AttributedString");

            var setPropMethod = _annotationType.GetMethods(InstFlags)
                .First(m =>
                {
                    var ps = m.GetParameters();
                    return m.ReturnType == typeof(void) && ps.Length == 2 &&
                           ps[0].ParameterType == typeof(string) && ps[1].ParameterType == _attributedStringType;
                });
            setPropMethod.Invoke(annotation, new[] { resolvedFieldName, string.IsNullOrEmpty(noteText) ? null : attrStr });

            NotifyCanvasAndDirty(client, fragment);

            return new
            {
                documentId = resolvedDocId,
                packageId = packageId.ToString(),
                widgetId,
                field = resolvedFieldName,
                text = noteText
            };
        });
    }

    public object UndoOrRedo(string documentId, bool isRedo, int steps)
    {
        return OnUi(() =>
        {
            var (_, resolvedDocId, client) = ResolveDocAndClient(documentId);
            int count = Math.Clamp(steps, 1, 20);
            string methodName = isRedo ? "Redo" : "Undo";
            for (int i = 0; i < count; i++)
            {
                InvokeMethod(client, methodName, new object?[] { null });
            }
            InvokeIfExists(client, "RefreshOuterObject");
            return new
            {
                documentId = resolvedDocId,
                action = methodName.ToLowerInvariant(),
                steps = count
            };
        });
    }

    // ==================== INTERNAL HELPERS ====================

    private object InstantiateWidget(object fragment, WidgetSpec spec)
    {
        var kind = (spec.Type ?? "rectangle").Trim().ToLowerInvariant();
        object MakeShape(int shapeCode, double? defaultCorner = null, double? defaultFontSize = null, bool? defaultBold = null)
        {
            var vecType = RequireType(AxureAssembly, "Axure.DocumentModel.Objects.VectorShape");
            var w = Activator.CreateInstance(
                vecType,
                fragment,
                Enum.ToObject(_shapeEnumType, shapeCode),
                "",
                Enum.ToObject(_vecLegacyEnumType, 0),
                false)!;
            if (defaultCorner.HasValue && !spec.CornerRadius.HasValue)
            {
                spec.CornerRadius = defaultCorner.Value;
            }
            if (defaultFontSize.HasValue && !spec.FontSize.HasValue)
            {
                spec.FontSize = defaultFontSize.Value;
            }
            if (defaultBold.HasValue && !spec.Bold.HasValue)
            {
                spec.Bold = defaultBold.Value;
            }
            return w;
        }

        return kind switch
        {
            "rectangle" or "box" or "rect" or "card" => MakeShape(0),
            "rounded_rect" or "rounded_rectangle" => MakeShape(0, defaultCorner: 8),
            "placeholder" => MakeShape(10),
            "ellipse" or "circle" or "oval" => MakeShape(15),
            "line_horizontal" or "hline" or "divider" => MakeShape(29),
            "line_vertical" or "vline" => MakeShape(30),
            "sticky_note" => MakeShape(34),
            "paragraph" or "text" or "label" => MakeShape(100, defaultCorner: 0),
            "heading_1" or "h1" => MakeShape(101, defaultFontSize: 32, defaultBold: true),
            "heading_2" or "h2" => MakeShape(102, defaultFontSize: 24, defaultBold: true),
            "heading_3" or "h3" => MakeShape(103, defaultFontSize: 18, defaultBold: true),
            "diamond" => MakeShape(203),
            "database" => MakeShape(213),
            "button" or "primary_button" => CreateByClass(fragment, kind == "primary_button" ? ConfigurePrimaryButtonDefaults(spec) : "Button"),
            "text_field" or "input" or "textbox" => CreateByClass(fragment, "TextBox"),
            "text_area" or "textarea" => CreateByClass(fragment, "TextArea"),
            "checkbox" => CreateByClass(fragment, "Checkbox"),
            "radio_button" or "radio" => CreateByClass(fragment, "RadioButton"),
            "droplist" or "select" or "combobox" => CreateByClass(fragment, "ComboBox"),
            "list_box" or "listbox" => CreateByClass(fragment, "ListBox"),
            "dynamic_panel" or "panel" => CreateByClass(fragment, "DynamicPanel"),
            "image" or "image_box" => CreateByClass(fragment, "ImageBox"),
            "inline_frame" or "iframe" => CreateByClass(fragment, "InlineFrame"),
            _ => throw new ArgumentException(
                $"Unknown widget type '{spec.Type}'. Supported types: rectangle, rounded_rect, card, ellipse, placeholder, label, paragraph, heading_1, heading_2, heading_3, line_horizontal, line_vertical, sticky_note, diamond, database, button, primary_button, text_field, text_area, checkbox, radio_button, droplist, list_box, dynamic_panel, image, inline_frame.")
        };
    }

    private static string ConfigurePrimaryButtonDefaults(WidgetSpec spec)
    {
        spec.FillColor ??= "#1677FF";
        spec.FontColor ??= "#FFFFFF";
        spec.BorderWidth ??= 0;
        spec.CornerRadius ??= 6;
        return "Button";
    }

    private object CreateByClass(object fragment, string shortClassName)
    {
        // Note: For Button with custom fill/radius, VectorShape Rectangle behaves identically to Axure's "Primary Button" library widget
        if (shortClassName == "Button")
        {
            var vecType = RequireType(AxureAssembly, "Axure.DocumentModel.Objects.VectorShape");
            return Activator.CreateInstance(
                vecType,
                fragment,
                Enum.ToObject(_shapeEnumType, 0),
                "",
                Enum.ToObject(_vecLegacyEnumType, 0),
                false)!;
        }
        var cls = RequireType(AxureAssembly, "Axure.DocumentModel.Objects." + shortClassName);
        return Activator.CreateInstance(cls, fragment)!;
    }

    private void ApplyWidgetSpec(object widget, WidgetSpec spec, bool isNew)
    {
        var kind = (spec.Type ?? "").Trim().ToLowerInvariant();
        if (isNew && (kind is "label" or "paragraph" or "text" or "heading_1" or "h1" or "heading_2" or "h2" or "heading_3" or "h3"))
        {
            spec.FillColor ??= "transparent";
            spec.BorderWidth ??= 0;
            spec.HorizontalAlign ??= "left";
        }

        if (spec.Name != null) SetProp(widget, "Name", spec.Name);
        if (spec.Text != null) SetProp(widget, "Text", spec.Text);
        if (spec.Visible.HasValue) SetProp(widget, "Visible", spec.Visible.Value);
        if (spec.Disabled.HasValue) SetProp(widget, "Disabled", spec.Disabled.Value);
        if (spec.Locked.HasValue) SetProp(widget, "IsLocked", spec.Locked.Value);

        ApplyPositionAndSize(widget, spec, isNew);

        var myStyle = GetProp(widget, "MyStyle")!;
        if (!string.IsNullOrWhiteSpace(spec.FillColor))
        {
            var fill = CreateSolidFill(spec.FillColor);
            SetProp(myStyle, "Fill", fill);
        }
        if (!string.IsNullOrWhiteSpace(spec.FontColor))
        {
            var fg = CreateSolidFill(spec.FontColor);
            SetProp(myStyle, "ForeGroundFill", fg);
        }
        if (!string.IsNullOrWhiteSpace(spec.BorderColor))
        {
            var bf = CreateSolidFill(spec.BorderColor);
            SetProp(myStyle, "BorderFill", bf);
        }
        if (spec.BorderWidth.HasValue)
        {
            SetProp(myStyle, "BorderWidth", spec.BorderWidth.Value);
        }
        if (spec.CornerRadius.HasValue)
        {
            SetProp(myStyle, "CornerRadius", spec.CornerRadius.Value);
        }
        if (spec.FontSize.HasValue)
        {
            SetProp(myStyle, "FontSize", spec.FontSize.Value);
        }
        if (!string.IsNullOrWhiteSpace(spec.FontName))
        {
            SetProp(myStyle, "FontName", spec.FontName);
        }
        if (spec.FontWeight.HasValue)
        {
            SetProp(myStyle, "FontWeight", spec.FontWeight.Value);
        }
        if (spec.Bold.HasValue && _boolOverrideEnumType != null)
        {
            SetProp(myStyle, "Bold", Enum.ToObject(_boolOverrideEnumType, spec.Bold.Value ? 1 : 2));
        }
        if (spec.Italic.HasValue && _boolOverrideEnumType != null)
        {
            SetProp(myStyle, "Italic", Enum.ToObject(_boolOverrideEnumType, spec.Italic.Value ? 1 : 2));
        }
        if (spec.Underline.HasValue)
        {
            SetProp(myStyle, "Underline", spec.Underline.Value);
        }
        if (spec.Opacity.HasValue)
        {
            SetProp(myStyle, "Opacity", Math.Clamp(spec.Opacity.Value, 0.0, 1.0));
        }
        if (!string.IsNullOrWhiteSpace(spec.HorizontalAlign) && _stringAlignEnumType != null)
        {
            SetProp(myStyle, "HorizontalAlignment", ParseAlignment(spec.HorizontalAlign));
        }
        if (!string.IsNullOrWhiteSpace(spec.VerticalAlign) && _stringAlignEnumType != null)
        {
            SetProp(myStyle, "VerticalAlignment", ParseAlignment(spec.VerticalAlign));
        }
        if (spec.PaddingLeft.HasValue) SetProp(myStyle, "PaddingLeft", spec.PaddingLeft.Value);
        if (spec.PaddingTop.HasValue) SetProp(myStyle, "PaddingTop", spec.PaddingTop.Value);
        if (spec.PaddingRight.HasValue) SetProp(myStyle, "PaddingRight", spec.PaddingRight.Value);
        if (spec.PaddingBottom.HasValue) SetProp(myStyle, "PaddingBottom", spec.PaddingBottom.Value);
    }

    private void ApplyPositionAndSize(object widget, WidgetSpec spec, bool isNew)
    {
        var rect = GetProp(widget, "Rect")!;
        double curX = (double)GetProp(rect, "X")!;
        double curY = (double)GetProp(rect, "Y")!;
        double curW = (double)GetProp(rect, "Width")!;
        double curH = (double)GetProp(rect, "Height")!;

        var myStyle = GetProp(widget, "MyStyle")!;

        if (isNew || spec.X.HasValue || spec.Y.HasValue)
        {
            double nx = spec.X ?? (isNew ? 0.0 : curX);
            double ny = spec.Y ?? (isNew ? 0.0 : curY);
            var pt = Activator.CreateInstance(_pointType, nx, ny)!;
            SetProp(myStyle, "Location", pt);
        }

        if (spec.Width.HasValue || spec.Height.HasValue)
        {
            double nw = Math.Max(1.0, spec.Width ?? curW);
            double nh = Math.Max(1.0, spec.Height ?? curH);
            var sz = Activator.CreateInstance(_sizeType, nw, nh)!;
            SetProp(myStyle, "Size", sz);
        }
    }

    private object CreateSolidFill(string colorText)
    {
        var axColor = ParseColor(colorText);
        return Activator.CreateInstance(_solidFillType, axColor)!;
    }

    private object ParseColor(string raw)
    {
        var s = raw.Trim();
        int a = 255, r = 0, g = 0, b = 0;

        if (s.Equals("transparent", StringComparison.OrdinalIgnoreCase) || s.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            a = 0;
        }
        else
        {
            if (s.StartsWith('#')) s = s[1..];
            if (s.Length == 3)
            {
                r = Convert.ToInt32(new string(s[0], 2), 16);
                g = Convert.ToInt32(new string(s[1], 2), 16);
                b = Convert.ToInt32(new string(s[2], 2), 16);
            }
            else if (s.Length == 6)
            {
                r = int.Parse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                g = int.Parse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                b = int.Parse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            else if (s.Length == 8)
            {
                r = int.Parse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                g = int.Parse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                b = int.Parse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                a = int.Parse(s[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            else
            {
                throw new ArgumentException($"Invalid color '{raw}'. Expected #RRGGBB, #RRGGBBAA, #RGB, or 'transparent'.");
            }
        }

        var colorBoxed = Activator.CreateInstance(_colorType)!;
        SetProp(colorBoxed, "A", a);
        SetProp(colorBoxed, "R", r);
        SetProp(colorBoxed, "G", g);
        SetProp(colorBoxed, "B", b);
        return colorBoxed;
    }

    private object ParseAlignment(string align)
    {
        var code = align.Trim().ToLowerInvariant() switch
        {
            "left" or "top" or "near" or "start" => 0,
            "center" or "middle" => 1,
            "right" or "bottom" or "far" or "end" => 2,
            _ => 1
        };
        return Enum.ToObject(_stringAlignEnumType!, code);
    }

    private object ParseWindowTarget(string? windowTarget)
    {
        var code = (windowTarget ?? "current").Trim().ToLowerInvariant() switch
        {
            "current" or "same" => 1,
            "new" or "new_window" or "blank" => 2,
            "popup" => 3,
            "parent" => 4,
            _ => 1
        };
        return Enum.ToObject(_linkTypeEnum, code);
    }

    private static object ParseEnumFlexible(Type enumType, string name)
    {
        if (Enum.TryParse(enumType, name, ignoreCase: true, out var val) && val != null)
        {
            return val;
        }
        var names = string.Join(", ", Enum.GetNames(enumType).Take(25));
        throw new ArgumentException($"Unknown {enumType.Name} '{name}'. Examples: {names}");
    }

    private object EnsureIxMap(object fragment, object targetOwner)
    {
        var getter = targetOwner.GetType().GetMethods(InstFlags)
            .FirstOrDefault(m => m.ReturnType == _ixMapType && m.GetParameters().Length == 0);
        var existing = getter?.Invoke(targetOwner, null);
        if (existing != null)
        {
            return existing;
        }

        var ctor = _ixMapType.GetConstructors(InstFlags).First(c => c.GetParameters().Length == 2 && c.GetParameters()[1].ParameterType != typeof(Guid));
        var created = ctor.Invoke(new[] { fragment, targetOwner });
        var setter = targetOwner.GetType().GetMethods(InstFlags)
            .FirstOrDefault(m => m.ReturnType == typeof(void) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == _ixMapType);
        setter?.Invoke(targetOwner, new[] { created });
        return created;
    }

    private object EnsureAnnotationViaMethod(object annotatableOwner)
    {
        // Reuse existing widget annotation from Diagram's AnnotationManager if already attached
        var enumType = typeof(IEnumerable<>).MakeGenericType(_annotationType);
        var existingListGetter = annotatableOwner.GetType().GetMethods(InstFlags)
            .FirstOrDefault(m => m.ReturnType == enumType && m.GetParameters().Length == 0);
        if (existingListGetter != null)
        {
            var existing = ((IEnumerable?)existingListGetter.Invoke(annotatableOwner, null))?.Cast<object>().FirstOrDefault();
            if (existing != null) return existing;
        }

        // Create and register new widget annotation via non-special 0-arg creator mCTX() -> Annotation
        var ensureMethod = annotatableOwner.GetType().GetMethods(InstFlags)
            .FirstOrDefault(m => !m.IsSpecialName && m.ReturnType == _annotationType && m.GetParameters().Length == 0);
        if (ensureMethod != null)
        {
            var ann = ensureMethod.Invoke(annotatableOwner, null);
            if (ann != null) return ann;
        }

        var prop = annotatableOwner.GetType().GetProperties(InstFlags).FirstOrDefault(p => p.PropertyType == _annotationType);
        var val = prop?.GetValue(annotatableOwner);
        if (val != null) return val;

        throw new InvalidOperationException($"Cannot create annotation on {annotatableOwner.GetType().Name}.");
    }

    private static object? GetProp(object target, string propName)
    {
        var prop = target.GetType().GetProperty(propName, InstFlags);
        return prop?.GetValue(target);
    }

    private static void SetProp(object target, string propName, object? value)
    {
        var prop = target.GetType().GetProperty(propName, InstFlags);
        if (prop != null && prop.CanWrite)
        {
            prop.SetValue(target, value);
        }
    }

    private static object? InvokeMethod(object target, string methodName, params object?[] args)
    {
        var methods = target.GetType().GetMethods(InstFlags).Where(m => m.Name == methodName).ToList();
        var match = methods.FirstOrDefault(m => m.GetParameters().Length == args.Length)
                    ?? methods.FirstOrDefault(m => m.GetParameters().Count(p => !p.IsOptional) <= args.Length && m.GetParameters().Length >= args.Length);

        if (match == null)
        {
            throw new MissingMethodException(target.GetType().FullName, methodName);
        }

        var ps = match.GetParameters();
        if (ps.Length > args.Length)
        {
            var padded = new object?[ps.Length];
            Array.Copy(args, padded, args.Length);
            for (int i = args.Length; i < ps.Length; i++)
            {
                padded[i] = ps[i].DefaultValue;
            }
            args = padded;
        }

        return match.Invoke(target, args);
    }

    private static void InvokeIfExists(object target, string methodName, params object?[] args)
    {
        try
        {
            var methods = target.GetType().GetMethods(InstFlags).Where(m => m.Name == methodName).ToList();
            if (methods.Count > 0)
            {
                InvokeMethod(target, methodName, args);
            }
        }
        catch
        {
        }
    }
}
