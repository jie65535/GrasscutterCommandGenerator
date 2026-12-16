// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using GrasscutterTools.Utils;

namespace GrasscutterTools.Modern
{
    internal sealed partial class PageEditor
    {
        internal void AboutCredits()
        {
            static Hyperlink Link(string title, string address)
            {
                var link = new Hyperlink(new Run(title)) { NavigateUri = new Uri(address), ToolTip = address };
                link.SetResourceReference(TextElement.ForegroundProperty, "Accent");
                AutomationProperties.SetName(link, title);
                link.RequestNavigate += (_, e) =>
                {
                    e.Handled = true;
                    UIUtil.OpenURL(address);
                };
                return link;
            }

            var heading = UiText.Settings.Acknowledgements;
            var body = new StackPanel();
            var card = new Border
            {
                Child = body, CornerRadius = new CornerRadius(13), Padding = new Thickness(18,16,18,12),
                Margin = new Thickness(0,0,0,14), BorderThickness = new Thickness(1)
            };
            card.SetResourceReference(Border.BackgroundProperty, "Card");
            card.SetResourceReference(Border.BorderBrushProperty, "Line");
            AutomationProperties.SetAutomationId(card, "AboutCredits");
            AutomationProperties.SetName(card, heading);
            columns[0].Children.Add(card);

            body.Children.Add(new TextBlock { Text = heading, FontSize = 16, FontWeight = FontWeights.SemiBold });
            var thanks = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap, LineHeight = 23, Margin = new Thickness(0,6,0,9),
                Text = UiText.Settings.ThankYouToEveryoneWhoContributedCode
            };
            thanks.Inlines.Add("  ");
            thanks.Inlines.Add(Link(UiText.Settings.Contributors,
                AboutHeader.ProjectUrl + "/graphs/contributors"));
            body.Children.Add(thanks);

            var projects = new WrapPanel();
            body.Children.Add(projects);
            void Project(string name, string url = null)
            {
                var item = new TextBlock { Margin = new Thickness(0,3,16,4), FontSize = 13 };
                if (url == null) item.Text = name;
                else
                {
                    var link = Link(name, url);
                    link.TextDecorations = null;
                    link.MouseEnter += (_, _) => link.TextDecorations = TextDecorations.Underline;
                    link.MouseLeave += (_, _) => link.TextDecorations = null;
                    item.Inlines.Add(link);
                }
                projects.Children.Add(item);
            }

            Project("Grasscutter", "https://github.com/Grasscutters/Grasscutter");
            Project("LunaGC-Renewed", "https://github.com/Merprose2/LunaGC-Renewed");
            Project("Open-Shen", "https://github.com/KingRainbow44/Open-Shen");
            Project("gc-opencommand-plugin", "https://github.com/jie65535/gc-opencommand-plugin");
            Project("AttackModifier", "https://github.com/NotThorny/AttackModifier");
            Project("AttackInfusedWithItem", "https://github.com/snoobi-seggs/AttackInfusedWithItem");
            Project("SwitchElementTraveller", "https://github.com/Penelopeep/SwitchElementTraveller");
            Project("CharacterBuilder", "https://github.com/Penelopeep/CharacterBuilder");
            Project("CharacterBuilderUpdate", "https://github.com/kaedari1/CharacterBuilderUpdate");
            Project("Genshin.gg", "https://genshin.gg/characters/");
            Project("KQM", "https://keqingmains.com/q/dendro-traveler-quickguide/");
            Project("Genshin Optimizer", "https://frzyc.github.io/genshin-optimizer/");
            Project("Inventory Kamera", "https://github.com/Andrewthe13th/Inventory_Kamera");
            Project("genshin-db", "https://github.com/theBowja/genshin-db");
            Project("BetterGI", "https://github.com/babalae/better-genshin-impact");
            Project("AnimeGameData", "https://gitlab.com/Dimbreath/animegamedata2");
            Project("AstaPS-Resource", "https://github.com/MeChen618/AstaPS-Resource");
            Project("Yatta (Project Amber)", "https://gi.yatta.moe/");
            Project("Enka.Network", "https://enka.network/");
            Project("GachaPoint", "https://github.com/GachaPoint/GachaPoint-Data");
            Project("dsh-gacha-hub", "https://github.com/Altermoe/dsh-gacha-hub");
            Project("Grasscutter_Banners");
            Project("PCL2", "https://github.com/Meloong-Git/PCL");
            Project("DeepSeek", "https://www.deepseek.com/");
            Project("OpenAI Codex (Astra)", "https://openai.com/codex/");

            var people = new TextBlock
            {
                Text = "foxievi (calciumcat)   ·   Zhaokugua   ·   theBowja   ·   Dimbreath   ·   Юрий Дворецкий   ·   EgorBron   ·   Dhar_Jinxed",
                FontSize = 13, Margin = new Thickness(0,8,0,3), TextWrapping = TextWrapping.Wrap
            };
            people.SetResourceReference(TextBlock.ForegroundProperty, "Subtle");
            body.Children.Add(people);
        }
    }
}
