// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Resources;
using System.Windows.Data;
using System.Windows.Markup;

namespace GrasscutterTools.Localization
{
    internal sealed class LocalizationService : INotifyPropertyChanged
    {
        // This order is also used by the four-column landmark and dungeon data.
        internal static readonly string[] Languages = { "zh-CN", "zh-TW", "en-US", "ru-RU" };
        internal static readonly string[] LanguageNames = { "简体中文", "繁體中文", "English", "Русский" };
        internal static readonly LocalizationService Current = new();
        private static readonly ConcurrentDictionary<string, ResourceManager> Managers = new();

        private LocalizationService() { }

        internal static int Index(CultureInfo culture)
        {
            string name = culture.Name;
            if (name.StartsWith("zh-Hant", StringComparison.OrdinalIgnoreCase) ||
                name is "zh-TW" or "zh-HK" or "zh-MO" or "zh-CHT") return 1;
            return culture.TwoLetterISOLanguageName switch
            {
                "zh" => 0, "ru" => 3, _ => 2
            };
        }

        // WPF may evaluate a delayed binding in the ExecutionContext that created
        // the dispatcher, even after the user has changed the application language.
        internal static CultureInfo Language => Properties.Resources.Culture ?? CultureInfo.CurrentUICulture;
        internal static int SelectedIndex => Index(Language);
        internal static string Select(string[] values, int offset = 0) => values[offset + SelectedIndex];

        internal static CultureInfo Resolve(string preference, CultureInfo system)
        {
            if (!string.IsNullOrWhiteSpace(preference))
            {
                try { system = CultureInfo.GetCultureInfo(preference); }
                catch (CultureNotFoundException) { /* Use the OS language for a damaged setting. */ }
            }
            return CultureInfo.GetCultureInfo(Languages[Index(system)]);
        }

        internal static void Apply(CultureInfo culture)
        {
            // Leave CurrentCulture alone. The user may prefer a different regional number format.
            CultureInfo.CurrentUICulture = culture;
            CultureInfo.DefaultThreadCurrentUICulture = culture;
            Properties.Resources.Culture = culture;
            Current.PropertyChanged?.Invoke(Current, new PropertyChangedEventArgs(Binding.IndexerName));
        }

        internal static string Get(string group, string key)
        {
            var resources = Managers.GetOrAdd(group, name =>
                new ResourceManager("GrasscutterTools.Localization.Resources." + name, typeof(LocalizationService).Assembly));
            return resources.GetString(key, Language)
                ?? throw new MissingManifestResourceException(group + "." + key);
        }

        internal static string WorkbenchText(string key) =>
            Properties.Resources.ResourceManager.GetString("Workbench" + key, Language);

        public event PropertyChangedEventHandler PropertyChanged;

        public string this[string resource]
        {
            get
            {
                int separator = resource.IndexOf('.');
                if (separator <= 0) throw new ArgumentException("Expected Group.Key", nameof(resource));
                return Get(resource.Substring(0, separator), resource.Substring(separator + 1));
            }
        }
    }

    // A real binding keeps existing XAML controls up to date without a strong event subscription.
    public sealed class TextExtension : MarkupExtension
    {
        private readonly string resource;

        public TextExtension(string resource) => this.resource = resource;

        public override object ProvideValue(IServiceProvider serviceProvider) =>
            new Binding("[" + resource + "]") { Source = LocalizationService.Current, Mode = BindingMode.OneWay }
                .ProvideValue(serviceProvider);
    }
}
