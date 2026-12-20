using System; // Keep for .NET 4.6
using System.Collections.Generic; // Keep for .NET 4.6
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq; // Keep for .NET 4.6
using System.Windows.Media;
using System.Xml;
using System.Xml.Serialization;

#region O_PROGRAM_DETERMINE_CAD_PLATFORM
#if ZWCAD
using ZwSoft.Windows;
#else
using Autodesk.Windows;
#endif
#endregion

namespace RibbonXml
{
    // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase
    [XmlInclude(typeof(RibbonToolTipDef))]
    [XmlInclude(typeof(PreviewToolTipDef))]
    [Description("This is an abstract base class for tooltips. " +
        "RibbonToolTip and PreviewToolTip are examples of tooltips.")]
    public abstract class RibbonToolTipBaseDef : RibbonBase
    {
        [XmlOut]
        [XmlAttribute("Title")]
        [DefaultValue(null)]
        [Description("Gets or sets the title text for the tooltip." +
            "The default value is null.")]
        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase_Title
        public string Title { get; set; } = null;

        [XmlOut]
        [XmlAttribute("Content")]
        [DefaultValue(null)]
        [Description("Gets or sets the main text of the tooltip, displayed below the title. " +
            "It can also be written as a child element <Content><![CDATA[...]]></Content>.")]
        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase_Content
        public string Content { get; set; } = null;

        [XmlOut]
        [XmlIgnore]
        [DefaultValue(null)]
        [Description("Gets or sets the image displayed next to the content of the tooltip. " +
            "Same lookup as the Image attribute of items (registered key, embedded resource or file).")]
        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase_Image
        public ImageSource Image { get; set; } = null;

        [XmlOut]
        [XmlIgnore]
        [DefaultValue(false)]
        [Description("Gets or sets the value indicating whether F1 help is enabled in the tooltip. " +
            "The default value is false (no \"Press F1 for more help\" line).")]
        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase_IsHelpEnabled
        public bool IsHelpEnabled { get; set; } = false;

        [XmlOut]
        [XmlIgnore]
        [DefaultValue(null)]
        [Description("Gets or sets the help file or web page opened by F1, used together with HelpTopic.")]
        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase_HelpSource
        public Uri HelpSource { get; set; } = null;

        [XmlOut]
        [XmlAttribute("HelpTopic")]
        [DefaultValue(null)]
        [Description("Gets or sets the topic in HelpSource opened by F1.")]
        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTipBase_HelpTopic
        public string HelpTopic { get; set; } = null;

        #region INTERNALS
        [XmlElement("Content")]
        public XmlCDataSection m_ContentCData
        {
            get => string.IsNullOrEmpty(Content) ? null : new XmlDocument().CreateCDataSection(Content);
            set { Content = value?.Value; }
        }

        [XmlAttribute("Image")]
        public string m_ImageSerializable
        {
            get => Image?.ToString() ?? "";
            set => Image = string.IsNullOrEmpty(value) ? null : RibbonXml.GetImageSource(value, null);
        }

        [XmlAttribute("IsHelpEnabled")]
        public string m_IsHelpEnabledSerializable
        {
            get => IsHelpEnabled.ToString();
            set
            {
                if (string.IsNullOrEmpty(value))
                {
                    // Passing the default value
                    IsHelpEnabled = false;
                    return;
                }
                IsHelpEnabled = value.Trim().Equals("TRUE", StringComparison.CurrentCultureIgnoreCase);
            }
        }

        [XmlAttribute("HelpSource")]
        public string m_HelpSourceSerializable
        {
            get => HelpSource?.ToString() ?? "";
            set => HelpSource = Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out Uri uri) ? uri : null;
        }
        #endregion

        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTip
        [Description("This class implements the standard tooltip, which can be used for a ribbon, a menu, the Quick Access Toolbar, and a status bar." +
            "This is a simple data class to store the tooltip information. " +
            "The actual tooltip is created in a standard format using a data template.")]
        public class RibbonToolTipDef : RibbonToolTipBaseDef
        {
            [XmlOut]
            [XmlAttribute("ExpandedContent")]
            [DefaultValue(null)]
            [Description("Gets or sets the text of the expanded (progressive) part of the tooltip, " +
                "displayed when the cursor stays over the item. " +
                "It can also be written as a child element <ExpandedContent><![CDATA[...]]></ExpandedContent>.")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTip_ExpandedContent
            public string ExpandedContent { get; set; } = null;

            [XmlOut]
            [XmlIgnore]
            [DefaultValue(null)]
            [Description("Gets or sets the image displayed in the expanded part of the tooltip. " +
                "Same lookup as the Image attribute of items (registered key, embedded resource or file).")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTip_ExpandedImage
            public ImageSource ExpandedImage { get; set; } = null;

            [XmlOut]
            [XmlAttribute("Command")]
            [DefaultValue(null)]
            [Description("Gets or sets the command name displayed in the tooltip.")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTip_Command
            public string Command { get; set; } = null;

            [XmlOut]
            [XmlAttribute("Shortcut")]
            [DefaultValue(null)]
            [Description("Gets or sets the keyboard shortcut displayed in the tooltip.")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTip_Shortcut
            public string Shortcut { get; set; } = null;

            [XmlOut]
            [XmlIgnore]
            [DefaultValue(true)]
            [Description("Gets or sets the value indicating whether the tooltip shows the expanded part progressively " +
                "(after a delay) or right away. " +
                "The default value is true.")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_RibbonToolTip_IsProgressive
            public bool IsProgressive { get; set; } = true;

            #region INTERNALS
            [XmlElement("ExpandedContent")]
            public XmlCDataSection m_ExpandedContentCData
            {
                get => string.IsNullOrEmpty(ExpandedContent) ? null : new XmlDocument().CreateCDataSection(ExpandedContent);
                set { ExpandedContent = value?.Value; }
            }

            [XmlAttribute("ExpandedImage")]
            public string m_ExpandedImageSerializable
            {
                get => ExpandedImage?.ToString() ?? "";
                set => ExpandedImage = string.IsNullOrEmpty(value) ? null : RibbonXml.GetImageSource(value, null);
            }

            [XmlAttribute("IsProgressive")]
            public string m_IsProgressiveSerializable
            {
                get => IsProgressive.ToString();
                set
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        // Passing the default value
                        IsProgressive = true;
                        return;
                    }
                    IsProgressive = value.Trim().Equals("TRUE", StringComparison.CurrentCultureIgnoreCase);
                }
            }
            #endregion
        }

        // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_PreviewToolTip
        [Description("This class implements the preview tooltip. " +
            "It shows the Image (fitted into 310 x 310) and a table of property and value rows, " +
            "written as <Item Property=\"...\" Value=\"...\" /> child elements.")]
        public class PreviewToolTipDef : RibbonToolTipBaseDef
        {
            [XmlOut]
            [XmlIgnore]
            [DefaultValue(true)]
            [Description("Gets or sets the value indicating whether the tooltip is shown progressively " +
                "(after a delay) or right away. " +
                "The default value is true.")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_PreviewToolTip_IsProgressive
            public bool IsProgressive { get; set; } = true;

            [XmlOut]
            [XmlIgnore]
            [Description("Gets or sets the property and value rows of the tooltip, from the <Item Property=\"...\" Value=\"...\" /> child elements.")]
            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_PreviewToolTip_Items
            public ObservableCollection<object> Items
                => new ObservableCollection<object>(m_Items
                    .Where(item => item != null)
                    .Select(item => (object)new PropertyValuePair(item.Property, item.Value)));

            #region INTERNALS
            [XmlElement("Item")]
            public List<PreviewItemDef> m_Items { get; set; } = new List<PreviewItemDef>();

            [XmlAttribute("IsProgressive")]
            public string m_IsProgressiveSerializable
            {
                get => IsProgressive.ToString();
                set
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        // Passing the default value
                        IsProgressive = true;
                        return;
                    }
                    IsProgressive = value.Trim().Equals("TRUE", StringComparison.CurrentCultureIgnoreCase);
                }
            }
            #endregion

            // https://help.autodesk.com/view/OARX/2026/CSY/?guid=OARX-ManagedRefGuide-Autodesk_Windows_PropertyValuePair
            [Description("Property and value row of PreviewToolTip.")]
            public class PreviewItemDef
            {
                [XmlAttribute("Property")]
                [Description("Name of the property, displayed right-aligned in the first column.")]
                public string Property { get; set; } = null;

                [XmlAttribute("Value")]
                [Description("Value of the property, displayed in the second column.")]
                public string Value { get; set; } = null;
            }
        }
    }
}
