// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Configuration;
using System.Globalization;
using System.Linq;

namespace GrasscutterTools.Properties
{
    // Only Workbench.proj includes this partial declaration. It selects the provider
    // before even the first access to Settings.Default, including in visual reviews.
    [SettingsProviderAttribute(typeof(FixtureSettingsProvider))]
    internal sealed partial class Settings { }

    public sealed class FixtureSettingsProvider : SettingsProvider
    {
        private readonly Dictionary<string, object> saved = new();

        public override string ApplicationName { get; set; } = "WorkbenchChecks";

        public override void Initialize(string name, NameValueCollection config) =>
            base.Initialize(nameof(FixtureSettingsProvider), config);

        public override SettingsPropertyValueCollection GetPropertyValues(SettingsContext context, SettingsPropertyCollection properties)
        {
            var result = new SettingsPropertyValueCollection();
            foreach (SettingsProperty property in properties)
            {
                var value = new SettingsPropertyValue(property);
                if (saved.TryGetValue(property.Name, out var data)) value.SerializedValue = data;
                result.Add(value);
            }
            return result;
        }

        public override void SetPropertyValues(SettingsContext context, SettingsPropertyValueCollection values)
        {
            foreach (SettingsPropertyValue value in values)
                if (value.IsDirty) saved[value.Name] = value.SerializedValue;
        }

        internal static void CheckIsolation()
        {
            var settings = Settings.Default;
            if (settings.Providers.Cast<SettingsProvider>().Single() is not FixtureSettingsProvider provider ||
                settings.Properties.Cast<SettingsProperty>().Any(p => p.Provider != provider))
                throw new InvalidOperationException("A workbench setting uses an external provider.");

            void CheckDefaults()
            {
                var uid = Convert.ToDecimal(settings.Properties[nameof(Settings.RemoteUid)].DefaultValue, CultureInfo.InvariantCulture);
                if (settings.RemoteUid != uid || settings.Host != "http://127.0.0.1:443" ||
                    !string.IsNullOrEmpty(settings.TokenCache) || settings.IsIncludeUID || !settings.MainFormSize.IsEmpty)
                    throw new InvalidOperationException("Unexpected initial workbench settings.");
            }

            CheckDefaults();
            settings.RemoteUid = 54321;
            settings.PageOrders = new StringCollection { "fixture" };
            settings.Save();
            settings.RemoteUid = 0;
            settings.PageOrders.Clear();
            settings.Reload();
            if (settings.RemoteUid != 54321 || settings.PageOrders?.Count != 1 || settings.PageOrders[0] != "fixture")
                throw new InvalidOperationException("In-memory settings did not survive reload.");

            provider.saved.Clear();
            settings.Reload();
            CheckDefaults();
        }
    }
}
