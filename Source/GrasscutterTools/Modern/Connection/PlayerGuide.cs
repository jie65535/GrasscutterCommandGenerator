// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GrasscutterTools.Game;
using GrasscutterTools.Pages;

namespace GrasscutterTools.Modern
{
    internal partial class Workbench
    {
        private (string Title, string Hint) HomeAction(BasePage page, string fallback, bool shen) => page switch
        {
            PageGiveItem => (GameActions.GiveItem, UiText.Help.GemsAndMora),
            PageAvatar when shen && !Capabilities.AvatarSkills => (GameActions.GiveAvatar, UiText.Help.LevelAndConstellations),
            PageAvatar => (GameActions.GiveAvatar, UiText.Help.TalentsAndStats),
            PageGiveArtifact => (UiText.Help.BuildArtifacts,
                UiText.Help.SetsAndStats),
            PageGiveWeapon when shen && !Capabilities.WeaponUpgrades => (GameActions.GiveWeapon, UiText.Help.Level1Refinement1),
            PageGiveWeapon => (GameActions.GiveWeapon, UiText.Help.LevelAndRefinement),
            PageScene => (GameActions.Teleport, UiText.Help.PlacesAndDomains),
            PageWeather when shen => HasShen(ShenUsage.Clock) ? (WeatherStudio.Caption, UiText.Shen.Clock)
                : (page.Text, WeatherStudio.LocalWeather),
            PageWeather => (WeatherStudio.Caption, UiText.Help.WeatherAndClock),
            PageQuest => (fallback, UiText.Help.StartOrFinish),
            PageAchievement when shen => (fallback, UiText.Help.BrowseOnly),
            PageAchievement => (fallback, UiText.Help.UnlockOrEdit),
            PageSpawn => (UiText.Help.Spawn, UiText.Help.SummonCreatures),
            PageOpenCommand => (ConnectionCenter.Caption, null),
            PageProxy => (UiText.Help.NetworkProxy, null),
            PageCustomCommands => (UiText.Help.SavedCommands, null),
            PageSetProp when shen => (UiText.Help.PlayerSettings, UiText.Shen.Property),
            PageSetProp => (UiText.Help.PlayerSettings,
                UiText.Help.WorldLevelAndStamina),
            PageSceneTag => (UiText.Help.SceneFlags, null),
            PageManagement when shen => (page.Text, UiText.Shen.PlayerStatus + " · " + UiText.Shen.Servers),
            PageManagement => (UiText.Help.PlayerAccess, null),
            PageTasks => (UiText.Help.RepeatActions, null),
            PageMail => (UiText.Help.InGameMail, null),
            _ => (fallback, null)
        };

        private static string FieldHint(string key, string title, int min, int max)
        {
            string hint = key switch
            {
                "Level" when max == 21 => UiText.Help.Optional,
                "Constellation" => UiText.Help.ConstellationLimit,
                "Skill" => UiText.Help.AllThreeTalents,
                "Refine" => UiText.Help.RefinementLimit,
                _ => null
            };
            return key == "Progress" ? UiText.Help.SetProgressTo
                : $"{title}   ·   {min} – {max}" + (hint == null ? "" : "   ·   " + hint);
        }

        private static string WishAmount(int amount)
        {
            if (amount < 160) return amount.ToString();
            int wishes = amount / 160;
            return amount + "\n" + (wishes == 1
                ? UiText.Help.OneWish
                : UiText.Help.WishCount(wishes));
        }

        private static string WishExampleTitle => UiText.Help.GetPrimogemsFor10Wishes;

        private void OpenWishExample()
        {
            // Selecting an example edits the form only. Never prepare or
            // send a command, even with automatic execution enabled.
            var page = (PageGiveItem)form.Pages[nameof(PageGiveItem)];
            page.DropMode = false;
            string name = GameData.Items?[201];
            if (string.IsNullOrWhiteSpace(name) || name == ItemMap.EmptyName) name = "201";
            catalogVisits[page.Name] = (name, 0, null, null);
            form.SelectPage(page);
            if (selectedEntry?.Page == page && selectedEntry.Id == "201" &&
                fields.TryGetValue("Amount", out var amount)) amount.Input.Text = "1600";
        }

        private void ShowGuide()
        {
            var panel = OpenPanel(Guide, UiText.Help.WhatWouldYouLikeToDo);
            TextBlock Hint(string text)
            {
                var note = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4,0,0) };
                note.SetResourceReference(ForegroundProperty, "Subtle");
                return note;
            }
            void Example(string title, string help, Action navigate)
            {
                var row = new StackPanel();
                row.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                row.Children.Add(Hint(help));
                var card = new Button
                {
                    Content = row, Margin = new Thickness(0,8,0,0), Padding = new Thickness(12,9,12,9),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                card.SetResourceReference(BackgroundProperty, "Paper");
                card.Click += (_, _) =>
                {
                    ((Popup)Guide.Tag).IsOpen = false;
                    navigate();
                };
                panel.Children.Add(card);
            }

            panel.Children.Add(Hint(UiText.Help.ExamplesOpenAPageWithoutSendingAn));
            Example(SupportGuide.Caption, UiText.Help.CanTConnectMissingACodeStuck, () =>
            {
                form.SelectPage(form.Pages[nameof(PageOpenCommand)]);
                connections.ShowSupport();
            });
            Example(WishExampleTitle,
                UiText.Help.StartWith1600PrimogemsCheckTheAmount,
                OpenWishExample);
            Example(UiText.Help.BuildACharacter,
                UiText.Help.ChooseACharacterThenAWeaponAnd,
                PickLoadoutCharacter);
            Example(UiText.Help.ExploreANewArea,
                IsShen
                    ? UiText.Help.SearchForAMapOrDomainFor
                    : UiText.Help.SearchForAMapOrDomainTo,
                () => form.NavigateTo<PageScene>());
            Example(UiText.Help.ConnectToAServer,
                IsShen
                    ? UiText.Help.ForOpenShenEnterTheAdminEndpoint
                    : UiText.Help.AskTheHostForTheOpenCommandAddress,
                () => form.NavigateTo<PageOpenCommand>());
        }
    }
}
