using System; // Keep for .NET 4.6
using System.Collections.Generic; // Keep for .NET 4.6
using System.Linq; // Keep for .NET 4.6
using DispatcherPriority = System.Windows.Threading.DispatcherPriority;

#region O_PROGRAM_DETERMINE_CAD_PLATFORM
#if ZWCAD
using AcApp = ZwSoft.ZwCAD.ApplicationServices;
using ZwSoft.ZwCAD.EditorInput;
using ZwSoft.Windows;
#else
using AcApp = Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.Windows;
#endif
#endregion

namespace RibbonXml
{
    public partial class RibbonXml
    {
        private readonly object _contextualLock = new object();
        // Tabs that should be visible (key = tab Id)
        private readonly Dictionary<string, ContextualRibbonTab> _activeContextualTabs = new Dictionary<string, ContextualRibbonTab>();
        // Explicit requests to apply on the next Idle event (key = tab Id, value = show and activate / hide)
        private readonly Dictionary<string, bool> _pendingContextualTabs = new Dictionary<string, bool>();
        private readonly Dictionary<Tuple<string, string>, Func<SelectionSet, bool>> _contextualTabConditions
            = new Dictionary<Tuple<string, string>, Func<SelectionSet, bool>>();
        private bool _isIdleHooked = false;
        // Last contextual tab the user had active, restored when CAD hides it on its own
        private ContextualRibbonTab _lastActiveContextualTab = null;

        public ContextualRibbonTab CreateContextualTab(string tabId, string tabName = null, string tabDescription = null)
            => CreateContextualTab<ContextualRibbonTab>(tabId, tabName, tabDescription);

        public ContextualRibbonTab CreateContextualTab(string tabId,
            Func<SelectionSet, bool> onSelectionMatch,
            string tabName = null,
            string tabDescription = null)
        {
            ContextualRibbonTab tab = CreateContextualTab<ContextualRibbonTab>(tabId, tabName, tabDescription);
            if (onSelectionMatch != null)
            {
                var selectionId = Tuple.Create(tab.Id, $"Selection={onSelectionMatch.GetHashCode()})");
                if (_contextualTabConditions.Count == 0)
                    AcApp.Core.Application.DocumentManager.MdiActiveDocument.ImpliedSelectionChanged += OnSelectionChanged;
                if (!_contextualTabConditions.ContainsKey(selectionId))
                    _contextualTabConditions.Add(selectionId, onSelectionMatch);
            }
            return tab;
        }

        public T CreateContextualTab<T>(string tabId,
                                        string tabName = null,
                                        string tabDescription = null) where T : ContextualRibbonTab, new()
        {
            string Id = tabId ?? throw new ArgumentNullException(nameof(tabId));
            T tab = (T)(_tabs.FirstOrDefault(t => t is T && t.Id == RibbonTab__Prefix + Id)
                ?? Ribbon?.Tabs?.FirstOrDefault(t => t is T _contextualTab && t.Id == RibbonTab__Prefix + Id));
            if (tab != null)
                return tab;
            tab = CreateTab<T>(tabId, tabName, tabDescription);
            tab.IsVisible = false;
            tab.IsContextualTab = true;
            ApplyOlderTheme(tab);
            // CAD hides contextual tabs on its own (command start/end, selection change),
            // show them again before the ribbon gets rendered, so the tab does not blink
            tab.PropertyChanged += (sender, e) =>
            {
                if (e.PropertyName != nameof(RibbonTab.IsVisible) || tab.IsVisible || Ribbon == null)
                    return;
                lock (_contextualLock)
                {
                    if (!_activeContextualTabs.ContainsKey(tab.Id))
                        return; // Hidden by us
                }
                Ribbon.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
                {
                    lock (_contextualLock)
                    {
                        if (!_activeContextualTabs.ContainsKey(tab.Id))
                            return;
                    }
                    if (Ribbon == null || tab.IsVisible || !Ribbon.Tabs.Contains(tab))
                        return;
                    // Don't steal activation from a contextual tab
                    bool wasActive = tab == _lastActiveContextualTab && Ribbon.ActiveTab?.IsContextualTab != true;
                    RibbonTab activeTab = Ribbon.ActiveTab;
                    Ribbon.ShowContextualTab(tab, false, wasActive);
                    if (wasActive)
                        tab.IsActive = true;
                    else if (activeTab != null && Ribbon.ActiveTab != activeTab && Ribbon.Tabs.Contains(activeTab))
                        Ribbon.ActiveTab = activeTab;
                }));
            };
            return tab;
        }

        internal void HideContextualTab(ContextualRibbonTab _contextualTab)
            => HideContextualTab(_contextualTab.Id);
        internal void ShowContextualTab(ContextualRibbonTab _contextualTab)
            => ShowContextualTab(_contextualTab.Id);

        private ContextualRibbonTab FindContextualTab(string _contextualId)
            => (ContextualRibbonTab)Ribbon?.Tabs?.FirstOrDefault(t => t.Id == _contextualId && t is ContextualRibbonTab);

        private void HideContextualTab(string _contextualId)
        {
            lock (_contextualLock)
            {
                if (!_activeContextualTabs.TryGetValue(_contextualId, out ContextualRibbonTab _contextualTab))
                    return;
                _contextualTab.ShowReasons.Clear();
                _activeContextualTabs.Remove(_contextualId);
                if (_lastActiveContextualTab == _contextualTab)
                    _lastActiveContextualTab = null;
                ScheduleContextualUpdate(_contextualId, show: false);
            }
        }

        private void ShowContextualTab(string _contextualId, string reason = "_manual")
        {
            ContextualRibbonTab _contextualTab = FindContextualTab(_contextualId);
            if (_contextualTab == null) // We dont need to draw or loop for tabs that does not exists anymore
                return;
            lock (_contextualLock)
            {
                _contextualTab.AddShowReason($"Manual({(string.IsNullOrEmpty(reason) ? "_manual" : reason)})");
                _activeContextualTabs[_contextualId] = _contextualTab;
                ScheduleContextualUpdate(_contextualId, show: true);
            }
        }

        // Must be called under _contextualLock
        private void ScheduleContextualUpdate(string _contextualId, bool show)
        {
            _pendingContextualTabs[_contextualId] = show;
            if (_isIdleHooked)
                return;
            AcApp.Core.Application.Idle += OnApplicationIdle;
            _isIdleHooked = true;
        }

        private void OnSelectionChanged(object sender, EventArgs eventArgs)
        {
            if (eventArgs == null)  // Case that happens when AutoCAD's main thread is occupied
                                    // and event was fired in the middle of cleaning up databases
                                    // [bug at: Autodesk AutoCAD 2017 #11387]
                return;
            AcApp.Document document = AcApp.Core.Application.DocumentManager.MdiActiveDocument;
            PromptSelectionResult result = document.Editor.SelectImplied();
            SelectionSet selection = result.Status == PromptStatus.OK && result.Value != null && result.Value.Count > 0
                ? result.Value
                : null;
            lock (_contextualLock)
            {
                foreach (KeyValuePair<Tuple<string, string>, Func<SelectionSet, bool>> pair in _contextualTabConditions)
                {
                    ContextualRibbonTab _contextualTab = _activeContextualTabs.TryGetValue(pair.Key.Item1, out ContextualRibbonTab var0)
                        ? var0
                        : FindContextualTab(pair.Key.Item1);
                    if (_contextualTab == null) // We dont need to draw or loop for tabs that does not exists anymore
                        continue;
                    if (selection == null)
                        // No selection is implied
                        _contextualTab.ShowReasons.RemoveAll(r => r.StartsWith("Selection("));
                    else if (pair.Value == null)
                        continue; // If for some reason Func<SelectionSet, bool>> will be null during tab creation
                                  // we will just skip handling this tab and treat it as normal one
                    else if (pair.Value.Invoke(selection))
                    {
                        _contextualTab.AddShowReason($"Selection({pair.Key.Item2})");
                        if (!_activeContextualTabs.ContainsKey(pair.Key.Item1))
                        {
                            _activeContextualTabs.Add(pair.Key.Item1, _contextualTab);
                            ScheduleContextualUpdate(pair.Key.Item1, show: true);
                        }
                        continue;
                    }
                    else
                        _contextualTab.DelShowReason($"Selection({pair.Key.Item2})");
                    if (_contextualTab.CanHide && _activeContextualTabs.Remove(pair.Key.Item1))
                        ScheduleContextualUpdate(pair.Key.Item1, show: false);
                }
            }
        }

        private void OnApplicationIdle(object sender, EventArgs eventArgs)
        {
            if (eventArgs == null)  // Case that happens when AutoCAD's main thread is occupied
                                    // and event was fired in the middle of cleaning up databases
                                    // [bug at: Autodesk AutoCAD 2017 #11387]
                return;
            List<KeyValuePair<string, bool>> pending;
            List<ContextualRibbonTab> active;
            lock (_contextualLock)
            {
                pending = _pendingContextualTabs.ToList();
                _pendingContextualTabs.Clear();
                active = _activeContextualTabs
                    .Where(p => !pending.Any(x => x.Key == p.Key))
                    .Select(p => p.Value)
                    .ToList();
                // Idle is needed only while some contextual tab is shown
                if (_activeContextualTabs.Count == 0)
                {
                    AcApp.Core.Application.Idle -= OnApplicationIdle;
                    _isIdleHooked = false;
                }
            }
            if (Ribbon == null)
                return;
            // Explicit requests, hide first, so switching between two contextual tabs happens in one step
            foreach (KeyValuePair<string, bool> pair in pending.OrderBy(p => p.Value))
            {
                ContextualRibbonTab _contextualTab = FindContextualTab(pair.Key);
                if (_contextualTab == null)
                    continue;
                if (!pair.Value)
                {
                    Ribbon.HideContextualTab(_contextualTab);
                    continue;
                }
                if (!_contextualTab.IsContextualTab)
                    _contextualTab.IsContextualTab = true;
                Ribbon.ShowContextualTab(_contextualTab, false, true);
                _contextualTab.IsActive = true;
            }
            // Tabs hidden by the CAD itself are shown again, active one is activated again
            foreach (ContextualRibbonTab _contextualTab in active)
            {
                if (_contextualTab.IsVisible || !Ribbon.Tabs.Contains(_contextualTab))
                    continue;
                bool wasActive = _contextualTab == _lastActiveContextualTab && Ribbon.ActiveTab?.IsContextualTab != true;
                RibbonTab activeTab = Ribbon.ActiveTab;
                if (!_contextualTab.IsContextualTab)
                    _contextualTab.IsContextualTab = true;
                Ribbon.ShowContextualTab(_contextualTab, false, wasActive);
                if (wasActive)
                    _contextualTab.IsActive = true;
                else if (activeTab != null && Ribbon.ActiveTab != activeTab && Ribbon.Tabs.Contains(activeTab))
                    Ribbon.ActiveTab = activeTab;
            }
            // Remember which contextual tab is active; forget it once the user switches to another tab himself
            if (Ribbon.ActiveTab is ContextualRibbonTab _activeContextual && _activeContextualTabs.ContainsValue(_activeContextual))
                _lastActiveContextualTab = _activeContextual;
            // While CAD's own contextual tab is active, keep ours remembered, so it gets activated again once CAD's tab closes
            else if (Ribbon.ActiveTab?.IsContextualTab != true && _activeContextualTabs.Values.All(t => t.IsVisible))
                _lastActiveContextualTab = null;
        }

        /// <summary>
        /// Represents a contextual Ribbon tab that can be shown for multiple reasons.
        /// The tab remains visible as long as there is at least one active reason.
        /// </summary>
        [XmlOut]
        public class ContextualRibbonTab : RibbonTab
        {
            /// <summary>
            /// Gets the list of reasons why this tab is currently shown.
            /// Each reason keeps the tab visible until it is removed or Hidden manually.
            /// </summary>
            public List<string> ShowReasons { get; private set; } = new List<string>();
            public virtual bool CanHide => ShowReasons.Count == 0;

            public void AddShowReason(string reason)
            {
                if (!string.IsNullOrWhiteSpace(reason) && !ShowReasons.Contains(reason))
                    ShowReasons.Add(reason);
            }

            public void DelShowReason(string reason)
            {
                if (!ShowReasons.Contains(reason))
                    return;
                ShowReasons.Remove(reason);
            }
        }
    }
}
