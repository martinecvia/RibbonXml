using System; // Keep for .NET 4.6
using System.Collections.Generic; // Keep for .NET 4.6
using System.Linq; // Keep for .NET 4.6
using System.IO;
using System.Reflection;
using System.Xml.Serialization;
using System.Collections.Specialized;
using System.Windows.Media.Imaging;
using System.Net;

using System.Diagnostics;

using Dispatcher = System.Windows.Threading.Dispatcher;
using EventSetter = System.Windows.EventSetter;
using FrameworkElement = System.Windows.FrameworkElement;
using ResourceDictionary = System.Windows.ResourceDictionary;
using RoutedEventHandler = System.Windows.RoutedEventHandler;
using Style = System.Windows.Style;
using Visibility = System.Windows.Visibility;
using WpfImage = System.Windows.Controls.Image;
using WpfMenuItem = System.Windows.Controls.MenuItem;

#region O_PROGRAM_DETERMINE_CAD_PLATFORM
#if ZWCAD
using AcApp = ZwSoft.ZwCAD.ApplicationServices;
using ZwSoft.Windows;
#else
using AcApp = Autodesk.AutoCAD.ApplicationServices;
#if !NET8_0_OR_GREATER
using Autodesk.Internal.Windows;
#endif
using Autodesk.Windows;
#endif
#endregion

using RibbonXml.Items;
using RibbonXml.Items.CommandItems;

namespace RibbonXml
{
    public partial class RibbonXml
    {
        public const string RibbonTab__Prefix = "RP_TAB_";  // Our prefix for tabs. so we can distinguish
                                                            // other tab's from AutoCAD.
                                                            // This also prevents using the same name from different applications.
        #region CONSTRUCTOR
        // Assemblies searched for embedded ribbon XML, the first one is the assembly that built this instance
        private readonly IReadOnlyList<Assembly> _lsAssemblies;
        private readonly IReadOnlyDictionary<string, string> _hwControllers;
        private readonly IReadOnlyDictionary<string, CommandHandler> _hwHandlers;
        private readonly Dictionary<string, BitmapImage> _mlImages;
        private readonly string _tPCommandHandler;
        internal RibbonXml(
            IReadOnlyList<Assembly> lsAssemblies,
            Dictionary<string, string> hwControllers,
            Dictionary<string, CommandHandler> hwHandlers,
            Dictionary<string, BitmapImage> mlImages,
            string hWCommandHandler = null)
        {
            _lsAssemblies = lsAssemblies;
            _hwControllers = hwControllers;
            _hwHandlers = hwHandlers;
            _mlImages = mlImages;
            _tPCommandHandler = hWCommandHandler;
        }
        #endregion

        private readonly List<RibbonTab> _tabs = new List<RibbonTab>();
        // Ribbon instance whose Tabs collection is watched, a new instance (ribbon closed and opened again) is hooked again
        private RibbonControl _hookedRibbon;
        private bool _isRibbonWatched = false;

        private RibbonControl Ribbon => ComponentManager.Ribbon;

        /// <summary>
        /// Gets the list of ribbon tabs (read-only). 
        /// You can add or remove tabs using AddTab/RemoveTab methods.
        /// </summary>
        public IReadOnlyList<RibbonTab> Tabs => _tabs.AsReadOnly();

        public RibbonTab CreateTab(string tabId, string tabName = null, string tabDescription = null)
            => CreateTab<RibbonTab>(tabId, tabName, tabDescription);

        /// <summary>
        /// Creates tabs from XML files saved on disk (not embedded), e.g. user defined ribbons.
        /// Tab Id is the file name, contextual tab is decided by the IsContextualTab attribute in the XML.
        /// Call it after all embedded tabs are created.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// Thrown when a file can't be deserialized or its Id or Name collides with an existing tab.
        /// Files processed before the failing one stay loaded.
        /// </exception>
        /// <param name="directory">Directory to search, <c>null</c> = directory of the assembly that built this instance.</param>
        /// <param name="searchPattern">File mask of loaded XML files.</param>
        public void CreateTabsFromDirectory(string dir = null, string searchPattern = "rp_*.xml")
        {
            dir = dir ?? Path.GetDirectoryName(_lsAssemblies[0].Location);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return;
            try
            {
                foreach (string lsFile in Directory.GetFiles(dir, searchPattern))
                {
                    string tabId = Path.GetFileNameWithoutExtension(lsFile);
                    RibbonTabDef tabDef;
                    try
                    {
                        using (FileStream stream = File.OpenRead(lsFile))
                            tabDef = DeserializeTab(stream);
                    }
                    catch (Exception exception)
                    {
                        throw new InvalidOperationException($"Ribbon file '{lsFile}' can't be loaded.", exception);
                    }
                    // Our tabs (also the ones waiting for the ribbon) and tabs of the CAD, if the ribbon already exists
                    RibbonTab duplicate = _tabs.Concat(Ribbon?.Tabs ?? Enumerable.Empty<RibbonTab>())
                        .FirstOrDefault(t => t.Id == RibbonTab__Prefix + tabId
                            || (!string.IsNullOrEmpty(tabDef.Name) && t.Name == tabDef.Name));
                    if (duplicate != null)
                        throw new InvalidOperationException($"Ribbon file '{lsFile}' was not loaded, " +
                            $"tab with the same Id or Name already exists (Id='{duplicate.Id}', Name='{duplicate.Name}').");
                    if (!tabDef.IsContextualTab)
                    {
                        CreateTab<RibbonTab>(tabId, tabDef, null);
                        continue;
                    }
                    ContextualRibbonTab tab = CreateTab<ContextualRibbonTab>(tabId, tabDef, null);
                    tab.IsVisible = false;
                    tab.IsContextualTab = true;
                    ApplyOlderTheme(tab);
                }
            }
            catch (Exception exception)
            {
                throw new InvalidOperationException($"Ribbon files from directory '{dir}' can't be loaded.", exception);
            }
        }

        #region INTERNALS
        internal static System.Windows.Media.ImageSource GetImageSource(string resourceName,
            string fallback)
        {
            if (resourceName == null && fallback == null) return null;
            if (ptr == null) throw new InvalidOperationException("RibbonDef instance is not built yet.");
            // Return cached image if it exists
            resourceName = resourceName ?? fallback;
            // Resource was not found, but fallback was registered, returns fallback
            if (ptr._mlImages.TryGetValue(resourceName, out BitmapImage var0))
                return var0;
            // External image on disk (absolute path or relative to the DLL), loaded once and cached under the given path
            try
            {
                string lsPath = Path.IsPathRooted(resourceName)
                    ? resourceName
                    : Path.Combine(Path.GetDirectoryName(ptr._lsAssemblies[0].Location) ?? string.Empty, resourceName);
                if (File.Exists(lsPath))
                {
                    BitmapImage bitMap = new BitmapImage();
                    bitMap.BeginInit();
                    bitMap.UriSource = new Uri(Path.GetFullPath(lsPath), UriKind.Absolute);
                    bitMap.CacheOption = BitmapCacheOption.OnLoad;
                    bitMap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                    bitMap.EndInit();
                    if (bitMap.CanFreeze)
                        bitMap.Freeze();
                    ptr._mlImages[resourceName] = bitMap;
                    return bitMap;
                }
            } catch (Exception) { } // Invalid path or not an image, continue with fallback
            if (fallback != null)
            {
                if (ptr._mlImages.TryGetValue(fallback, out BitmapImage var1))
                    return var1;
                Assembly lsAssembly = Assembly.GetExecutingAssembly();
                string fallbackPath = lsAssembly?.GetManifestResourceNames()
                    .FirstOrDefault(r => r.EndsWith(fallback, StringComparison.OrdinalIgnoreCase));
                if (fallbackPath != null)
                {
                    try
                    {
                        using (Stream stream = lsAssembly?.GetManifestResourceStream(fallbackPath))
                        {
                            if (stream == null) return null;
                            BitmapImage bitMap = new BitmapImage();
                            bitMap.BeginInit();
                            bitMap.StreamSource = stream;
                            bitMap.CacheOption = BitmapCacheOption.OnLoad;
                            bitMap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                            bitMap.EndInit();
                            // To make it thread safe and immutable
                            if (bitMap.CanFreeze)
                                bitMap.Freeze();
                            ptr._mlImages[Path.GetFileNameWithoutExtension(fallback)] = bitMap;
                            return bitMap;
                        }
                    } catch (Exception) { return null; }
                }
            }
            return null;
        }

        /// <summary>
        /// Gets a handler for the given command string.
        /// Returns a default <see cref="CommandHandler.CommandHandlerDef"/> if the command is not registered.
        /// </summary>
        internal static CommandHandler GetHandler(string command)
        {
            if (string.IsNullOrEmpty(command))
                return null;
            if (ptr == null)
                throw new InvalidOperationException("RibbonDef instance is not built yet.");
            if (ptr._hwHandlers.TryGetValue(command, out CommandHandler handler))
                return handler;
            try
            {
                if (ptr._tPCommandHandler != null)
                    return (CommandHandler)Activator.CreateInstance(Type.GetType(ptr._tPCommandHandler), command);
            } catch (Exception) { }
            return new CommandHandler.CommandHandlerDef(command); // Default, which will just execute command
        }

        #endregion
        #region PRIVATE
        private T CreateTab<T>(string tabId,
                               string tabName = null,
                               string tabDescription = null) where T : RibbonTab, new()
            => CreateTab<T>(tabId, tabId == null ? null : LoadResourceRibbon(tabId), tabDescription);

        private T CreateTab<T>(string tabId,
                               RibbonTabDef tabDef,
                               string tabDescription) where T : RibbonTab, new()
        {
            string Id = tabId ?? throw new ArgumentNullException(nameof(tabId));
            // Our tabs are searched too, so a tab created before the ribbon existed is not created twice
            T tab = (T)(_tabs.FirstOrDefault(t => t.Id == RibbonTab__Prefix + Id)
                ?? Ribbon?.Tabs?.FirstOrDefault(t => t.Id == RibbonTab__Prefix + Id));
            if (tab != null)
                return tab; // We really don't want to process same tab multiple times,
                            // there is no point in that
            tab = tabDef?.Transform(new T()) ?? new T();
            // Without the ribbon (not created yet, or turned off) the tab is built anyway
            // and added to the ribbon by WatchRibbon once the ribbon exists
            Ribbon?.Tabs?.Add(tab);
            tab.Id = RibbonTab__Prefix + Id;  // We want to mark these tabs as ours
                                              // For further compatibility and to prevent being overriden.
            if (tabDef != null)
            {
                foreach (RibbonPanelDef panelDef in tabDef.m_Panels)
                {
                    // Setting up cookie must happend before transforming to reference item
                    string cookie = tab.Id;
                    panelDef.Cookie = panelDef.Cookie.Replace("%Parent", cookie);
                    cookie += $";{panelDef.Id}";
                    RibbonPanel panelRef = panelDef.Transform(new RibbonPanel());
                    panelRef.UID = panelDef.Id; // For some reason panel can't have Id
                    RegisterControl(panelRef, panelDef);
                    if (panelDef.m_Source == null)
                        continue;
                    tab.Panels.Add(panelRef);
                    panelDef.m_Source.Cookie = panelDef.m_Source.Cookie.Replace("%Parent", cookie);
                    cookie += $";{panelDef.m_Source.Id}";
                    panelRef.Source = panelDef.m_Source.Transform(RibbonPanelSourceDef.SourceFactory[panelDef.m_Source.GetType()]());
                    RegisterControl(panelRef.Source, panelDef.m_Source);
                    foreach (RibbonItemDef itemDef in panelDef.m_Source.m_Items)
                    {
                        itemDef.Cookie = itemDef.Cookie.Replace("%Parent", cookie);
                        cookie += $";{itemDef.Id}";
                        RibbonItem itemRef = ProcessRibbonItem(itemDef, panelDef, cookie, currentDepth: 0); // Directly setting currentDepth to zero here,
                                                                                                            // because sometimes C# keeps refference to previous currentDepth, which is odd 
                                                                                                            // even tho function has default value defined,
                                                                                                            // so some might think it will take the default value.
                                                                                                            // This is a compiler issue with .NET 4.6 NDP46-KB3045557-x86-x64
                                                                                                            // RibbonItem null definitions will break CAD ribbon instance
                        if (itemRef != null)
                            panelRef.Source.Items.Add(itemRef);
                    }
                }
            }
            tab.IsEnabled = true;
            if (!string.IsNullOrEmpty(tabDescription))
                tab.Description = tabDescription;
            tab.UID = tab.Id;
            tab.IsContextualTab = false;
            if (tabDef != null)
                RegisterControl(tab, tabDef);
            _tabs.Add(tab);
            WatchRibbon();
            return tab;
        }

        /// <summary>
        /// We want to keep our tabs displayed at all costs, the tabs are added (again) to the ribbon when:
        /// - the ribbon is created (it did not exist when the tabs were created, or it was closed and opened again),
        /// - the contents of the ribbon tabs changed dramatically (Reset),
        /// - the workspace changed (WSCURRENT), the CAD may drop tabs it does not know.
        /// Hooked once, on the first created tab.
        /// </summary>
        private void WatchRibbon()
        {
            if (!_isRibbonWatched)
            {
                _isRibbonWatched = true;
                ComponentManager.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == "Ribbon")
                        HookRibbon();
                };
                AcApp.Core.Application.SystemVariableChanged += (s, e) =>
                {
                    if (string.Equals(e.Name, "WSCURRENT", StringComparison.OrdinalIgnoreCase))
                        RestoreTabs();
                };
            }
            HookRibbon();
        }

        private void HookRibbon()
        {
            RibbonControl ribbon = Ribbon;
            if (ribbon == null || ribbon == _hookedRibbon)
                return;
            _hookedRibbon = ribbon;
            ribbon.Tabs.CollectionChanged += (s, e) =>
            {
                // The contents of the collection changed dramatically
                if (e.Action == NotifyCollectionChangedAction.Reset)
                    // Defer to avoid reentrancy
                    ribbon.Dispatcher?.BeginInvoke(new Action(RestoreTabs));
            };
            // Tabs created before this ribbon instance existed
            RestoreTabs();
            // Contextual tabs created without the ribbon could not copy the theme of the CAD contextual tabs
            foreach (ContextualRibbonTab contextualTab in _tabs.OfType<ContextualRibbonTab>())
                ApplyOlderTheme(contextualTab);
        }

        private void RestoreTabs()
        {
            RibbonControl ribbon = Ribbon;
            if (ribbon == null || _tabs.Count == 0)
                return;
            foreach (RibbonTab reAdd in _tabs)
            {
                // If for some reason tab still exists, ignore it
                if (ribbon.Tabs.Contains(reAdd))
                    continue;
                ribbon.Tabs.Add(reAdd);
            }
        }

        // Searches embedded XML in all registered assemblies, the first match wins
        private RibbonTabDef LoadResourceRibbon(string resourceName)
        {
            foreach (Assembly lsAssembly in _lsAssemblies)
            {
                try
                {
                    string manifestResource = lsAssembly.GetManifestResourceNames()
                        .FirstOrDefault(resource => resource.EndsWith($"{resourceName}.xml", StringComparison.OrdinalIgnoreCase));
                    if (manifestResource == null) continue;
                    using (Stream stream = lsAssembly.GetManifestResourceStream(manifestResource))
                        return stream == null ? default : DeserializeTab(stream);
                } catch (Exception) { return default; }
            }
            return default;
        }

        // XmlSerializer with XmlRootAttribute generates a new assembly on every construction, so it is cached
        private static XmlSerializer _tabSerializer;
        private static RibbonTabDef DeserializeTab(Stream stream)
        {
            if (_tabSerializer == null)
                _tabSerializer = new XmlSerializer(typeof(RibbonTabDef), new XmlRootAttribute("RibbonTab"));
            return (RibbonTabDef)_tabSerializer.Deserialize(stream);
        }

        private RibbonItem ProcessRibbonItem(RibbonItemDef itemDef, RibbonPanelDef panelDef, string cookie,
            int currentDepth = 0) // this signalizes how many hops had happend during reccursion,
                                  // we don't want to be stack-overflowed, so depth is actually checked limited
        {
            // Too deep or unsupported item type is ignored
            if (currentDepth < 4 && RibbonItemDef.ItemsFactory.ContainsKey(itemDef.GetType()))
            {
                itemDef.Cookie = itemDef.Cookie.Replace("%Parent", cookie);
                RibbonItem itemRef = itemDef.Transform(RibbonItemDef.ItemsFactory[itemDef.GetType()]());
                // Rich tooltip replaces the plain ToolTip attribute
                switch (itemDef.m_ToolTipDef)
                {
                    case RibbonToolTipBaseDef.RibbonToolTipDef toolTip:
                        itemRef.ToolTip = toolTip.Transform(new RibbonToolTip());
                        break;
                    case RibbonToolTipBaseDef.PreviewToolTipDef toolTip:
                        itemRef.ToolTip = toolTip.Transform(new PreviewToolTip());
                        break;
                    // Without a tooltip the CAD creates one from Name, Text and Description, always with F1 help,
                    // so the same tooltip is created here without it
                    case null when itemDef.ToolTip == null && itemDef.IsToolTipEnabled
                                   && !string.IsNullOrWhiteSpace(itemDef.Name ?? itemDef.Text):
                        itemRef.ToolTip = new RibbonToolTip
                        {
                            Title = (itemDef.Name ?? itemDef.Text).Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' '),
                            Content = itemDef.Description,
                            IsHelpEnabled = false
                        };
                        break;
                }
                switch (itemDef)
                {
                    case RibbonRowPanelDef item:
                        List<RibbonItemDef> children;
                        if (item.m_Source != null && item.m_Items.Count != 0)
                        {
                            item.m_Source.Cookie = item.m_Source.Cookie.Replace("%Parent", item.Id);
                            cookie += $";{item.m_Source.Id}";
                            item.m_Source.m_Items.AddRange(item.m_Items);
                            children = item.m_Source.m_Items;
                            ((RibbonRowPanel)itemRef).Source = item.m_Source.Transform(new RibbonSubPanelSource()); // Not sure if transformation should happen here
                        }
                        else
                        {
                            children = item.m_Items;
                        }
                        RibbonItemCollection target = ((RibbonRowPanel)itemRef).Source?.Items ?? ((RibbonRowPanel)itemRef).Items;
                        foreach (RibbonItemDef childDef in children)
                        {
                            // The following item types are not supported in this collection: RibbonRowPanel and RibbonPanelBreak
                            if (childDef is RibbonRowPanelDef || childDef is RibbonPanelBreakDef)
                                continue;
                            RibbonItem childRef = ProcessRibbonItem(childDef, panelDef, $"{cookie}", currentDepth + 1);
                            if (childRef != null)
                                target.Add(childRef);
                        }
                        break;
                    case RibbonListDef.RibbonComboDef item:
                        // If ItemsBinding is set to a valid binding, this collection should not be modified
                        // An exception is thrown if the Items collection is modified when ItemsBinding is not null
                        if (((RibbonList)itemRef).ItemsBinding == null && item.m_Items.Count > 0)
                        {
                            // Either Items or ItemsBinding can be used to manage the collection, but not both
                            foreach (RibbonItemDef childDef in item.m_Items)
                            {
                                RibbonItem childRef = ProcessRibbonItem(childDef, panelDef, $"{cookie}", currentDepth + 1);
                                if (childRef != null)
                                    ((RibbonList)itemRef).Items.Add(childRef);
                            }
                        }
                        foreach (RibbonItemDef childDef in item.m_MenuItems)
                        {
                            RibbonCommandItem childRef = (RibbonCommandItem)ProcessRibbonItem(childDef, panelDef, $"{cookie}", currentDepth + 1);
                            if (childRef != null)
                                ((RibbonCombo)itemRef).MenuItems.Add(childRef);
                        }
                        break;
                    case RibbonListButtonDef item:
                        if (item is RibbonListButtonDef.RibbonMenuButtonDef)
                            HandleRibbonMenuButton((RibbonListButton)itemRef);
                        foreach (RibbonItemDef childDef in item.m_Items)
                        {
                            switch (item)
                            {
                                case RibbonListButtonDef.RibbonMenuButtonDef _:
                                    if (!(childDef is RibbonMenuItemDef) && !(childDef is RibbonSeparatorDef))
                                        continue;
                                    break;
                                case RibbonListButtonDef.RibbonRadioButtonGroupDef _:
                                    if (!(childDef is RibbonToggleButtonDef))
                                        continue;
                                    break;
                                default:
                                    if (!(childDef is RibbonCommandItemDef) && !(childDef is RibbonSeparatorDef))
                                        continue;
                                    break;
                            }
                            RibbonItem childRef = ProcessRibbonItem(childDef, panelDef, $"{cookie}", currentDepth + 1);
                            if (childRef != null)
                                ((RibbonListButton)itemRef).Items.Add(childRef);
                        }
                        break;
                    case RibbonMenuItemDef item:
                        foreach (RibbonItemDef childDef in item.m_Items)
                        {
                            if (!(childDef is RibbonMenuItemDef) && !(childDef is RibbonSeparatorDef))
                                continue;
                            RibbonItem childRef = ProcessRibbonItem(childDef, panelDef, $"{cookie}", currentDepth + 1);
                            if (childRef != null)
                                ((RibbonMenuItem)itemRef).Items.Add(childRef);
                        }
                        break;
                }
                RegisterControl(itemRef, itemDef);
                return itemRef;
            }
            return null;
        }

        const BindingFlags staticMembers = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
        private static void HandleRibbonMenuButton(RibbonListButton button)
        {
#if ZWCAD
            const string utilTypeName = "ZwSoft.Private.Windows.RibbonUtil", checkMarkName = "CheckGlyph", iconName = "MenuItemIcon";
#else
            const string utilTypeName = "Autodesk.Private.Windows.RibbonUtil", checkMarkName = "mCheckMark", iconName = "mIcon";
#endif
            Type util = button.GetType().Assembly.GetType(utilTypeName);
            if (util == null) return;

            var strict = util.GetMethod("GetGenericResourceStrict", staticMembers)?.Invoke(null, new object[] { "MenuItemStyle" }) as Style;
            Style menuItemStyle = new Style(typeof(WpfMenuItem), strict);
            menuItemStyle.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
            {
                WpfMenuItem menuItem = (WpfMenuItem)sender;

                if (!menuItem.IsCheckable 
                && menuItem.Template?.FindName(checkMarkName, menuItem) is FrameworkElement checkMark
                && checkMark.Parent is FrameworkElement checkColumn)
                checkColumn.Visibility = Visibility.Collapsed;

                if (!(menuItem.DataContext is RibbonItem item) || item.LargeImage == null) return;
                if (!(menuItem.Icon is WpfImage image) || !(menuItem.Template?.FindName(iconName, menuItem) is FrameworkElement icon)) return;
                image.Source = item.LargeImage;
                icon.Width = icon.Height = 32;
            })));

#if ZWCAD
            if (util.GetProperty("GenericResourceDictionary", staticMembers)?.GetValue(null) 
            is ResourceDictionary zwStyleDictionary && !zwStyleDictionary.Contains("DisabledImageOpacity"))
                zwStyleDictionary["DisabledImageOpacity"] = 0.4;
#endif

            PropertyInfo menuItemStyleProperty = button.GetType().GetProperty("MenuItemStyle");
            if (menuItemStyleProperty != null)
            {
                menuItemStyleProperty.SetValue(button, menuItemStyle);
                return;
            }

            if (strict == null || !(util.GetField("mGenericResourceDictionary", staticMembers)?.GetValue(null) 
                is ResourceDictionary styleDictionary))
                return;
            button.DropDownOpened += (sender, _) =>
            {
                styleDictionary["MenuItemStyle"] = menuItemStyle;
                Dispatcher.CurrentDispatcher.BeginInvoke(new Action(() => styleDictionary["MenuItemStyle"] = strict));
            };
        }

        private void RegisterControl(object itemRef, RibbonBase itemDef)
        {
            if (!string.IsNullOrEmpty(itemDef.Id) && _hwControllers.TryGetValue(itemDef.Id, out string hwWrapper))
            {
                try
                {
                    (Type.GetType(hwWrapper)?.GetConstructors()?
                        .FirstOrDefault(ctor =>
                        {
                            ParameterInfo[] parameters = ctor.GetParameters();
                            return parameters.Length == 2
                                && parameters[0].ParameterType.IsAssignableFrom(itemRef.GetType())
                                && parameters[1].ParameterType.IsAssignableFrom(itemDef.GetType());
                        }))?.Invoke(new object[] { itemRef, itemDef });
                } catch (Exception) { }
            }
        }

        private void ApplyOlderTheme(ContextualRibbonTab tab)
        {
#if !NET8_0_OR_GREATER && !ZWCAD
            T CloneBrush<T>(T brush) where T : class
            => brush == null ? null : (brush as dynamic).Clone();
            // Older AutoCAD versions have bug with template,
            // so it will just pick random template in the current list and apply it to context
            // My fix is that I'll copy Theme from a Hatch tab
            RibbonTab slave = Ribbon?.Tabs?.FirstOrDefault(t => t.IsContextualTab
                && (t.Id == "ACAD.RBN_01738148"
                    || t.Name == "Hatch Editor"          // English
                    || t.Name == "Éditeur de hachures"   // French
                    || t.Name == "Schraffur-Editor"      // German
                    || t.Name == "Editor tratteggio"     // Italian
                    || t.Name == "Edytor kreskowania"    // Polish
                    || t.Name == "Vytváření šraf"        // Czech
                ));
            if (tab.Theme == null
                && slave?.Theme is TabTheme theme)
            {
                tab.Theme = new TabTheme
                {
                    InnerBorder = CloneBrush(theme.InnerBorder),
                    OuterBorder = CloneBrush(theme.OuterBorder),
                    PanelBackground = CloneBrush(theme.PanelBackground),
                    PanelBackgroundVerticalLeft = CloneBrush(theme.PanelBackgroundVerticalLeft),
                    PanelBackgroundVerticalRight = CloneBrush(theme.PanelBackgroundVerticalRight),
                    PanelBorder = CloneBrush(theme.PanelBorder),
                    PanelDialogBoxLauncherBrush = CloneBrush(theme.PanelDialogBoxLauncherBrush),
                    PanelSeparatorBrush = CloneBrush(theme.PanelSeparatorBrush),
                    PanelTitleBackground = CloneBrush(theme.PanelTitleBackground),
                    PanelTitleBorderBrushVertical = CloneBrush(theme.PanelTitleBorderBrushVertical),
                    PanelTitleForeground = CloneBrush(theme.PanelTitleForeground),
                    RolloverTabHeaderForeground = CloneBrush(theme.RolloverTabHeaderForeground),
                    SelectedTabHeaderBackground = CloneBrush(theme.SelectedTabHeaderBackground),
                    SelectedTabHeaderForeground = CloneBrush(theme.SelectedTabHeaderForeground),
                    SlideoutPanelBorder = CloneBrush(theme.SlideoutPanelBorder),
                    TabHeaderBackground = CloneBrush(theme.TabHeaderBackground)
                };
            }
#endif
        }
        #endregion
        private static RibbonXml ptr { get; set; }
        internal static RibbonXml DefPtr(RibbonXml m_Instance)
        {
            if (m_Instance == null)
                throw new InvalidOperationException("RibbonDef instance is not allowed to be built reflectively.");
            if (ptr == null)
                ptr = m_Instance;
            return ptr;
        }
    }
    #region BUILDER
    /// <summary>
    /// Builder for configuring ribbon tabs, command handlers, and images
    /// before creating a <see cref="RibbonXml"/> instance.
    /// </summary>
    public sealed class Builder
    {
        private readonly Dictionary<string, string> _controls = new Dictionary<string, string>();
        private readonly Dictionary<string, Tuple<string, BitmapImage>> _bitImages 
            = new Dictionary<string, Tuple<string, BitmapImage>>();
        private readonly Dictionary<string, CommandHandler> _handlers
            = new Dictionary<string, CommandHandler>();

        private readonly List<Assembly> _assemblies = new List<Assembly>();

        private string _defaultHandler;

        /// <summary>
        /// Registers another assembly whose embedded ribbon XML can be created with CreateTab / CreateContextualTab.
        /// The assembly that calls <see cref="Build"/> is always searched first.
        /// </summary>
        /// <returns>Current <see cref="Builder"/> instance.</returns>
        public Builder RegisterResourceAssembly(Assembly assembly)
        {
            if (assembly == null)
                throw new ArgumentNullException(nameof(assembly));
            if (!_assemblies.Contains(assembly))
                _assemblies.Add(assembly);
            return this;
        }

        /// <summary>
        /// Sets the default command handler type.
        /// </summary>
        /// <param name="handler">
        /// The type of the handler to use as default for commands
        /// that do not have an explicit handler assigned.
        /// </param>
        /// <exception cref="ArgumentNullException">
        /// Thrown if <paramref name="handler"/> is <c>null</c>.
        /// </exception>
        /// <returns>Current <see cref="Builder"/> instance.</returns>
        public Builder SetDefaultHandler(Type handler)
        {
            if (handler == null) return this;
            if (!typeof(CommandHandler).IsAssignableFrom(handler))
                throw new ArgumentException($"CommandHandler must be of type {typeof(CommandHandler).FullName}", nameof(handler));
            _defaultHandler = handler.AssemblyQualifiedName;
            return this;
        }

        /// <summary>
        /// Registers a command handler for a ribbon command.
        /// </summary>
        /// <param name="handler">The handler delegate associated with the command.</param>
        /// <exception cref="ArgumentNullException">
        /// Thrown if <paramref name="handler"/> is <c>null</c>.
        /// </exception>
        /// <returns>Current <see cref="Builder"/> instance.</returns>
        public Builder RegisterCommandHandler(CommandHandler handler)
        {
            _handlers[handler.Command] = handler ?? throw new ArgumentNullException(nameof(handler));
            return this;
        }

        /// <summary>
        /// Registers a custom ribbon control type with a string identifier.
        /// </summary>
        /// <param name="Id">Unique identifier for the control.</param>
        /// <returns>Current <see cref="Builder"/> instance.</returns>
        public Builder RegisterControlsType<T>(string id)
            where T : IControlHandler
        {
            if (string.IsNullOrEmpty(id))
                throw new ArgumentNullException(nameof(id));
            _controls[id] = typeof(T).AssemblyQualifiedName;
            return this;
        }

        /// <summary>
        /// Registers an image from a file path, URI, or embedded resource.
        /// </summary>
        /// <param name="key">Unique key for the image.</param>
        /// <param name="lsPathOrURI">Path, URI, or resource name of the image.</param>
        /// <returns>Current <see cref="Builder"/> instance.</returns>
        public Builder RegisterImage(string key, string lsPathOrURI)
        {
            if (!_bitImages.ContainsKey(key))
#pragma warning disable CS8619 // Typ odkazu s možnou hodnotou null v hodnotě neodpovídá cílovému typu.
                _bitImages[key] = Tuple.Create(lsPathOrURI, (BitmapImage)null);
#pragma warning restore CS8619 // Typ odkazu s možnou hodnotou null v hodnotě neodpovídá cílovému typu.
            return this;
        }

        /// <summary>
        /// Registers an already loaded <see cref="BitmapImage"/> with a key.
        /// </summary>
        /// <param name="key">Unique key for the image.</param>
        /// <param name="bitMap"><see cref="BitmapImage"/> instance.</param>
        /// <returns>Current <see cref="Builder"/> instance.</returns>
        public Builder RegisterImage(string key, BitmapImage bitMap)
        {
            if (!_bitImages.ContainsKey(key))
#pragma warning disable CS8619 // Typ odkazu s možnou hodnotou null v hodnotě neodpovídá cílovému typu.
                _bitImages[key] = Tuple.Create((string)null, bitMap);
#pragma warning restore CS8619 // Typ odkazu s možnou hodnotou null v hodnotě neodpovídá cílovému typu.
            return this;
        }

        /// <summary>
        /// Builds a fully configured <see cref="RibbonXml"/> instance with all
        /// registered controls, command handlers, and images.
        /// </summary>
        /// <returns>New <see cref="RibbonXml"/> object.</returns>
        public RibbonXml Build()
        {
            Dictionary<string, BitmapImage> bitMaps = new Dictionary<string, BitmapImage>();
            Assembly assembly = Assembly.GetCallingAssembly() ?? Assembly.GetExecutingAssembly();
            foreach (KeyValuePair<string, Tuple<string, BitmapImage>> pair in _bitImages)
            {
                // Not sure how this can happen, but let's keep it safe
                if (pair.Value.Item1 == null && pair.Value.Item2 == null) continue;
                if (pair.Value.Item2 != null)
                {
                    // User passed valid BitMap
                    bitMaps[pair.Key] = pair.Value.Item2;
                    continue;
                }
                string lsURI = pair.Value.Item1;
                if (string.IsNullOrWhiteSpace(lsURI))
                    continue;
                try
                {
                    BitmapImage bitMap = null;
                    Uri URI = null;
                    if (Uri.TryCreate(lsURI, UriKind.Absolute, out var var0))
                    {
                        if (var0.IsFile)
                        {
                            string lcPath = var0.LocalPath;
                            try
                            {
                                if (File.Exists(lcPath))
                                    URI = new Uri(lcPath, UriKind.Absolute);
                            } catch (Exception) { }
                        }
                        else if (var0.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                        {
                            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
#pragma warning disable SYSLIB0014 // WebRequest, HttpWebRequest, ServicePoint, WebClient jsou zastaralé
                            using (WebClient client = new WebClient())
                            {
                                byte[] data = client.DownloadData(var0);
                                using (MemoryStream stream = new MemoryStream(data))
                                {
                                    if (stream == null)
                                        continue;
                                    bitMap = new BitmapImage();
                                    bitMap.BeginInit();
                                    bitMap.StreamSource = stream;
                                    bitMap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                                    bitMap.CacheOption = BitmapCacheOption.OnLoad;
                                    bitMap.EndInit();
                                    // To make it thread safe and immutable
                                    bitMap.Freeze();
                                }
                            }
#pragma warning restore SYSLIB0014 // WebRequest, HttpWebRequest, ServicePoint, WebClient jsou zastaralé
                        }
                        else if (var0.Scheme.StartsWith("pack", StringComparison.OrdinalIgnoreCase))
                            URI = new Uri(lsURI, UriKind.Absolute);
                    }
                    if (URI == null && bitMap == null)
                    {
                        URI = (Path.IsPathRooted(lsURI) 
                                ? lsURI 
                                : Path.GetFullPath(Path.Combine(Path.GetDirectoryName(assembly.Location) ?? string.Empty, lsURI))
                            ) is string lsPath && File.Exists(lsPath) 
                            ? new Uri(lsPath, UriKind.Absolute)
                            : null;
                    }
                    if (URI != null && bitMap == null)
                    {
                        bitMap = new BitmapImage();
                        bitMap.BeginInit();
                        bitMap.UriSource = URI;
                        bitMap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                        bitMap.CacheOption = BitmapCacheOption.OnLoad;
                        bitMap.EndInit();
                        if (bitMap.CanFreeze)
                            bitMap.Freeze();
                    }

                    if (bitMap == null)
                    {
                        string[] manifest = assembly.GetManifestResourceNames();
                        string resourceName = assembly.GetManifestResourceNames()
                            .FirstOrDefault(r => string.Equals(r, lsURI, StringComparison.OrdinalIgnoreCase))
                            ?? manifest.FirstOrDefault(r => r.EndsWith("." + Path.GetFileName(lsURI), StringComparison.OrdinalIgnoreCase))
                            ?? manifest.FirstOrDefault(r => r.EndsWith(lsURI, StringComparison.OrdinalIgnoreCase));
                        // Resource does not have valid name
                        if (resourceName == null)
                            continue;
                        using (Stream stream = assembly.GetManifestResourceStream(resourceName))
                        {
                            if (stream == null || stream.Length < 4)
                                continue;
                            byte[] header = new byte[4];
#if NET8_0_OR_GREATER
                            stream.ReadExactly(header);
#else
                            stream.Read(header, 0, header.Length);
#endif

                            // Checks if resolved image stream is a loadable image
                            if (!((header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47) || // PNG (89 50 4E 47)
                                (header[0] == 0xFF && header[1] == 0xD8) ||                                             // JPG (FF D8)
                                (header[0] == 0x42 && header[1] == 0x4D) ||                                             // BMP (42 4D = "BM")
                                (header[0] == 0x00 && header[1] == 0x00 && header[2] == 0x01 && header[3] == 0x00) ||   // ICO (00 00 01 00)
                                (header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46 && header[3] == 0x38) ||   // GIF (ASCII "GIF8")
                                (header[0] == 0x49 && header[1] == 0x49 && header[2] == 0x2A) ||
                                (header[0] == 0x4D && header[1] == 0x4D && header[2] == 0x00 && header[3] == 0x2A)))    // TIFF ("II*" or "MM*")
                                continue;
                            stream.Position = 0;          // Resets the stream back to the position it was before read,
                                                          // this way we can check other formats not caught by header-types
                            bitMap = new BitmapImage();
                            bitMap.BeginInit();
                            bitMap.StreamSource = stream;
                            bitMap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                            bitMap.CacheOption = BitmapCacheOption.OnLoad;
                            bitMap.EndInit();
                            // To make it thread safe and immutable
                            if (bitMap.CanFreeze)
                                bitMap.Freeze();
                        }
                    }
                    if (bitMap != null)
                        bitMaps[pair.Key] = bitMap;
                }
                catch (Exception exception)
                {
                    Debug.WriteLine($"[&RibbonXml] Failed to load image:\n" +
                        $"  Key: '{pair.Key}'\n" +
                        $"  Path: '{lsURI}'\n" +
                        $"  Message: {exception.Message}\n" +
                        $"  Trace: {exception.StackTrace}\n" +
                        $"--- END OF STACK");
                }
            }
            List<Assembly> assemblies = new List<Assembly> { assembly };
            assemblies.AddRange(_assemblies.Where(a => a != assembly));
            RibbonXml def = new RibbonXml(
                assemblies,
                new Dictionary<string, string>(_controls),
                new Dictionary<string, CommandHandler>(_handlers),
                bitMaps,
                _defaultHandler
            );
            return RibbonXml.DefPtr(def);
        }
    }
#endregion
}