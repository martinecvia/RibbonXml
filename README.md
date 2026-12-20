# RibbonXml

[![License](https://img.shields.io/badge/license-Apache%202.0-blue.svg)](LICENSE)
[![Build Status](https://img.shields.io/github/actions/workflow/status/martinecvia/RibbonXml/github-ci.yml)](https://github.com/martinecvia/RibbonXml/actions)
[![CodeFactor](https://www.codefactor.io/repository/github/martinecvia/ribbonxml/badge)](https://www.codefactor.io/repository/github/martinecvia/ribbonxml)
[![Last Commit](https://img.shields.io/github/last-commit/martinecvia/RibbonXml)](https://github.com/martinecvia/RibbonXml/commits/main)
[![AutoCAD Versions](https://img.shields.io/badge/AutoCAD-2017→2026-orange.svg)](https://www.autodesk.com)
[![ZWCAD Support](https://img.shields.io/badge/ZWCAD-Supported-green.svg)](https://www.zwsoft.com)
[![BricsCAD Support](https://img.shields.io/badge/BricsCAD-Unsupported-red.svg)](https://www.bricsys.com)

A comprehensive collection of Ribbon XML utilities for AutoCAD (2017–2026) and ZWCAD, designed to simplify the process of building custom tabs, panels, and commands.

Supported Platforms
- AutoCAD: 2017 through 2026
- ZWCAD: Latest builds
- Framework Support:
  - .NET Framework 4.6
  - .NET Framework 4.7 (ZWCAD)
  - .NET 8.0 (AutoCAD)
---
## Key Features

- Define ribbon tabs, panels, and controls using straightforward XML files
- Automatically load ribbon definitions from embedded resources
- Support for contextual ribbon tabs that appear based on selection conditions
- Custom command handlers for enhanced functionality
- Flexible image loading from files, URIs, or embedded resources
- Cross-platform compatibility with both AutoCAD and ZWCAD
- Tabs survive the CAD: created before the ribbon exists, after the ribbon is reopened and after a workspace change
- User ribbons loaded from XML files on disk
- Rich tooltips (title, content, expanded content, images, command, shortcut, F1 help)
---

# Getting Started
Clone the repository to begin:
```bash
git clone https://github.com/martinecvia/RibbonXml.git
```
```csharp
using RibbonXml;

var ribbon = new RibbonXml.Builder()
    .SetDefaultHandler(typeof(MyCommandHandler))   // Optional default handler
    .RegisterCommandHandler(new MyCommandHandler("MYCMD"))
    .RegisterImage("MyIcon", "Resources/myicon.png")
    .Build();
// Create a standard ribbon tab
var myTab = ribbon.CreateTab("MyTools", "My Tools", "Custom Toolset");
// Create a contextual tab that appears based on conditions
var contextual = ribbon.CreateContextualTab(
    "SelectionTools",
    selection => selection.Count > 0,
    "Selection Tools"
);
```

### Adding the library to your project
RibbonXml is a shared project, its code is compiled into your add-in. Import it in your `.csproj`
and reference the CAD assemblies of the version you build for:
```xml
<Import Project="..\RibbonXml\Shared\Shared.projitems" Label="Shared" />
```
- AutoCAD: `AdWindows.dll`, `AcCoreMgd.dll`, `AcDbMgd.dll`, `AcMgd.dll`
- ZWCAD: `ZdWindows.dll`, `ZwDatabaseMgd.dll`, `ZwManaged.dll` and define the `ZWCAD` symbol

Ribbon XML files are added to your project as embedded resources. `CreateTab("rp_MyTab")` and
`CreateContextualTab("rp_MyTab")` look for a resource ending with `rp_MyTab.xml`, first in the assembly
that called `Build()`, then in assemblies added with `RegisterResourceAssembly`.

### Builder
| Method | Purpose |
|---|---|
| `SetDefaultHandler(Type)` | `CommandHandler` type created for every `CommandHandler` attribute without a registered handler |
| `RegisterCommandHandler(CommandHandler)` | Handler for one command string |
| `RegisterControlsType<T>(id)` | `IControlHandler` created for every item, panel or tab with this `Id` (constructor `(target, definition)`) |
| `RegisterImage(key, pathOrUri)` / `RegisterImage(key, BitmapImage)` | Image used by `Image` / `LargeImage` attributes with this key (file, `http(s)`, `pack` URI or embedded resource) |
| `RegisterResourceAssembly(Assembly)` | Another assembly searched for embedded ribbon XML |

Without a registered handler a `CommandHandler` attribute is sent to the command line of the active document
(`SendStringToExecute`).

### Tabs
- `CreateTab(tabId)` creates a tab from the embedded XML `tabId.xml`.
- `CreateContextualTab(tabId)` creates a hidden contextual tab, `CreateContextualTab(tabId, selection => ...)`
  shows it while the implied selection matches the condition.
- `CreateTabsFromDirectory(dir, "rp_*.xml")` creates tabs from XML files on disk (default directory: the directory
  of the assembly that called `Build()`). The file name is the tab id, the `IsContextualTab` attribute of the root
  decides the kind of tab. It throws `InvalidOperationException` when a file can't be loaded or its Id or Name is
  already used, files loaded before stay loaded.
- `Tabs` lists the created tabs. Their `Id` gets the prefix `RP_TAB_`.

Tabs can be created before the ribbon exists (CAD started with the ribbon turned off, add-in loaded early).
They are built right away and added to the ribbon once it is created. The library also adds its tabs again
when the ribbon is closed and opened again, when the ribbon tabs are reset and when the workspace changes (`WSCURRENT`).

## XML Configuration
Define your ribbon structure using clean, readable XML:
```xml
<?xml version="1.0" encoding="utf-8" standalone="yes" ?>
<RibbonTab xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" 
           IsVisible="True" KeyTip="RP" 
           Name="RoadPAC2" Title="RoadPAC2" IsEnabled="True" 
           IsPanelEnabled="True" AllowTearOffContextualPanels="False">
    
    <RibbonPanel FloatingOrientation="Vertical" CanToggleOrientation="True" IsEnabled="True">
        <RibbonPanelSource Title="RoadPAC">
            <DialogLauncher Text="Open Project Folder" CommandHandler="RP_PROSPECTOR_NEW" />
            
            <RibbonButton Text="Launch RoadPAC" Name="Launch RoadPAC" ShowText="True" 
                         Size="Large" Orientation="Vertical" ShowImage="True"
                         LargeImage="rp_logo_blue_32"
                         CommandHandler="XX:RoadpacNET7.exe" />
            
            <RibbonButton Text="Project ToolSpace" Size="Large" Orientation="Vertical" 
                         ShowText="True" LargeImage="rp_AbstractClass_32" 
                         CommandHandler="RP_PROSPECTOR" />
            
            <RibbonSeparator Id="AcRibbonSeparator" SeparatorStyle="Spacer" />
            
            <RibbonRowPanel>
                <RibbonButton Text="Open Solution (.rpsol)" ShowText="True" 
                             Image="rp_FolderBrowserDialogControl_16" 
                             CommandHandler="RP_PROSPECTOR_SOLUTION" />
                <RibbonRowBreak />
                <RibbonButton Text="New Project" ShowText="True" 
                             Image="rp_AddEntity_16" 
                             CommandHandler="RP_PROSPECTOR_NEW" />
            </RibbonRowPanel>
        </RibbonPanelSource>
    </RibbonPanel>
</RibbonTab>
```
Bool and enum values are case-insensitive (`True`, `true`), an empty value means the default value.
Panels, row panels and menus can be nested up to 4 levels, deeper items are ignored.

### Rich tooltips
Every item can have a `RibbonToolTip` or `PreviewToolTip` child, it replaces the plain `ToolTip` attribute:
```xml
<RibbonButton Text="Run DTM" CommandHandler="RUNDTM" LargeImage="dtm_32" Size="Large">
    <RibbonToolTip Title="Run DTM" Command="RUNDTM" Shortcut="Ctrl+D"
                   Image="dtm_32" ExpandedImage="dtm_preview"
                   HelpSource="https://example.com/help" HelpTopic="dtm">
        <Content><![CDATA[Starts the digital terrain model.]]></Content>
        <ExpandedContent><![CDATA[Longer description shown when the cursor stays over the button.]]></ExpandedContent>
    </RibbonToolTip>
</RibbonButton>
```
`Content` and `ExpandedContent` can be written as attributes too. Images use the same lookup as `Image` of items.

`PreviewToolTip` shows a preview image (fitted into 310 x 310) and a table of property and value rows:
```xml
<RibbonButton Text="Styles" CommandHandler="STYLES">
    <PreviewToolTip Title="Styles" Content="Available styles" IsProgressive="False" Image="style_preview">
        <Item Property="Font" Value="Arial" />
        <Item Property="Height" Value="2.5" />
    </PreviewToolTip>
</RibbonButton>
```
`Image` and `ExpandedImage` of `RibbonToolTip` are drawn at their own size, the size in the tooltip follows
the DPI saved in the image file (96 DPI = 1 pixel per unit).
`Title`, `Content`, `Image`, `IsHelpEnabled`, `HelpSource` and `HelpTopic` are common to both tooltips,
`ExpandedContent`, `ExpandedImage`, `Command`, `Shortcut` belong to `RibbonToolTip` and `IsProgressive` to both.

### Images
`Image` and `LargeImage` are looked up as a key registered with `RegisterImage`, then as a file
(absolute or relative to the directory of the assembly that called `Build()`).
An image that is not found (also an empty value) is replaced by a default icon.

### Menu button items
Items of `RibbonMenuButton` are drawn without the check mark column and with the 32 px `LargeImage`
when it is set (`Image` otherwise). AutoCAD 2024+ and ZWCAD support it through `RibbonListButton.MenuItemStyle`,
AutoCAD 2017–2023 through the generic menu item style replaced while the menu opens.
---
This project is licensed under the Apache License 2.0
