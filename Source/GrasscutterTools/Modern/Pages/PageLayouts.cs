// Grasscutter Tools
// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using GrasscutterTools.Game;
using GrasscutterTools.Game.Mail;
using GrasscutterTools.Modern;
using static GrasscutterTools.Modern.PageEditor;

namespace GrasscutterTools.Pages
{
    internal partial class PageOpenCommand
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.KeyDown(NUDRemotePlayerId, NUDRemotePlayerId_KeyDown);
            ui.KeyDown(NUDVerificationCode, NUDVerificationCode_KeyDown);
            ui.KeyDown(TxtToken, TxtToken_KeyDown);
            ui.KeyDown(TxtHost, TxtHost_KeyDown);
            ui.Tab(TPConsoleCheck,
                Row(LblToken),
                Row(TxtToken),
                Row(BtnConsoleConnect),
                Row(LblConsoleTip));
            ui.Tab(TPPlayerCheck,
                Row(LblRemotePlayerId, NUDRemotePlayerId),
                Row(BtnSendVerificationCode),
                Row(LblVerificationCode, NUDVerificationCode),
                Row(BtnConnectOpenCommand, LnkRCHelp));
            ui.Section(0, LblHost.Text,
                Row(TxtHost, BtnQueryServerStatus),
                Row(LblHostTip));
            ui.Section(0, GrpServerStatus.Text,
                Row(LblPlayerCountLabel, LblPlayerCount),
                Row(LblServerVersionLabel, LblServerVersion),
                Row(LnkOpenCommandLabel, LblOpenCommandSupport));
            ui.Section(1, GrpRemoteCommand.Text,
                Row(TPOpenCommandCheck));
            ui.Section(1, LnkGOODHelp.Text,
                Row(LblGOODHelp),
                Row(ButtonOpenGOODImport),
                Row(LnkInventoryKamera, LnkLinks));
        }
    }

    internal partial class PageProxy
    {
        internal bool StartWithApp { get => ChkAutoStart.Checked; set => ChkAutoStart.Checked = value; }

        internal override void BuildEditor(PageEditor ui)
        {
            ui.NetworkProxy(TxtHost, ChkAutoStart, BtnStartProxy, BtnDestroyCert, LnkEavesdrop, LnkAbout);
        }
    }

    internal partial class PageGiveArtifact
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.Icons(CmbArtifactSet, i =>
            {
                int setId = GameData.ArtifactCats.Ids[i];
                int piece = GameData.Artifacts.Ids.LastOrDefault(id => id / 1000 == setId);
                return piece > 0 ? "Artifact/" + piece : null;
            });
            ui.Icons(CmbArtifactPart, i =>
            {
                if (CmbArtifactSet.SelectedIndex < 0 || i >= availableSlots.Length) return null;
                int setId = GameData.ArtifactCats.Ids[CmbArtifactSet.SelectedIndex];
                int piece = ArtifactBuild.ResolveId(setId, (int)NUDArtifactStars.Value, availableSlots[i]);
                return piece > 0 ? "Artifact/" + piece : null;
            });
            ui.Click(LblClearSubAttrCheckedList, LblClearSubAttrCheckedList_Click);
            ui.Section(0, LblArtifactSet.Text,
                Row(CmbArtifactSet),
                Row(LblArtifactPart, CmbArtifactPart),
                Row(LblArtifactName),
                Row(LblArtifactStars, NUDArtifactStars),
                Row(LblArtifactLevel, NUDArtifactLevel, LblArtifactLevelTip),
                Row(LblMainAttribution),
                Row(CmbMainAttribution),
                Row(LnkCharacterBuilder));
            ui.Section(1, LblSubAttribution.Text,
                Row(CmbSubAttribution),
                Row(CmbSubAttributionValue),
                Row(NUDSubAttributionTimes, BtnAddSubAttr),
                Row(ListSubAttributionChecked),
                Row(LblClearSubAttrCheckedList));
        }
    }

    internal partial class PageCustomCommands
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.KeyDown(TxtCustomName, TxtCustomName_KeyDown);
            ui.Section(0, GrpCustomCommands.Text,
                Row(FLPCustomCommands));
            ui.Section(1, LblCustomName.Text,
                Row(TxtCustomName),
                Row(BtnSaveCustomCommand, BtnRemoveCustomCommand),
                Row(BtnAddHotKey));
            ui.Section(1, null,
                Row(BtnLoadCustomCommands, BtnExportCustomCommands),
                Row(LnkResetCustomCommands));
        }
    }

    internal partial class PageHotKey
    {
        internal bool GlobalKeys { get => ChkEnableGlobal.Checked; set => ChkEnableGlobal.Checked = value; }

        internal override void BuildEditor(PageEditor ui)
        {
            ui.HotKeyList(ChkEnableGlobal, LvHotKeyList);
            ui.HotKeyForm(TxtTag, TxtHotKey, GetCommand, SaveHotKey, BtnRemove);
        }
    }

    internal partial class PageGiveItem
    {
        internal override ResourceListBox ResourceList => ListGameItems;
    }

    internal partial class PageGiveWeapon
    {
        internal override ResourceListBox ResourceList => ListWeapons;
    }

    internal partial class PageAchievement
    {
        internal override ResourceListBox ResourceList => ListAchievements;
    }

    internal partial class PageQuest
    {
        internal override ResourceListBox ResourceList => ListQuest;
    }

    internal partial class PageManagement
    {
        internal override void BuildEditor(PageEditor ui)
        {
            if (ui.IsShen)
            {
                ui.PlayerManagement();
                return;
            }
            ui.OpenCommandOnly(BtnPermAdd, BtmPermRemove, BtnPermList, BtnBan, BtnUnban);
            bool SpecificPermission() => NUDPermUID.Value > 0 && !string.IsNullOrWhiteSpace(CmbPerm.Text);
            ui.ButtonState(BtnPermAdd, () => UiText.Player.Grant, SpecificPermission);
            ui.ButtonState(BtmPermRemove, () => UiText.Player.Revoke, SpecificPermission);
            ui.ButtonState(BtnPermList, () => UiText.Player.ListPermissions, () => NUDPermUID.Value > 0);
            ui.ButtonState(BtnPermClear, () => UiText.Player.ClearAllPermissions,
                () => NUDPermUID.Value > 0);
            ui.PermissionPanel(GrpPermission.Text, NUDPermUID, CmbPerm, BtnPermList, BtnPermAdd, BtmPermRemove, BtnPermClear);
            ui.AccountPanel(GrpAccount.Text, ChkAccountSetUid, NUDAccountUid, (deleting, name) =>
                PrepareAccount(deleting ? BtnDeleteAccount : BtnCreateAccount, name, !deleting && ChkAccountSetUid.Checked));
            ui.ModerationPanel(GrpBanPlayer.Text, LblBanUID, NUDBanUID, DTPBanEndTime, TxtBanReason, BtnBan, BtnUnban);
        }
    }

    internal partial class PageMail
    {
        internal override ResourceListBox ResourceList => ListMailSelectableItems;

        internal override void BuildEditor(PageEditor ui)
        {
            ui.Icons(ListMailSelectableItems, MailIcon);
            ui.Icons(ListMailItems, MailIcon);
            bool single = ui.Available.Has(ShenUsage.Mail);
            ui.ShowWhen(NUDMailRecipient, () => RbMailSendToPlayer.Checked);
            ui.ShowWhen(LblMailItemsLabel, () => ListMailItems.Items.Count > 0);
            ui.ShowWhen(ListMailItems, () => ListMailItems.Items.Count > 0);
            ui.ShowWhen(BtnDeleteMailItem, () => ListMailItems.Items.Count > 0);
            ui.ButtonState(BtnAddMailItem, () => UiText.Player.AttachItem,
                () => ListMailSelectableItems.SelectedIndex >= 0 &&
                    (!single || MailItems.Count < 10 && NUDMailItemCount.Value <= 1_000_000));
            ui.ButtonState(BtnDeleteMailItem, () => UiText.Player.RemoveSelectedItem,
                () => ListMailItems.SelectedIndex >= 0);
            bool Everyone() => RbMailSendToAll.Checked;
            // Recipient 0 is a broadcast in the mail model, even in single-player mode.
            ui.LocalButton(BtnSendMail, () => AddMailToList(new Mail
            {
                Title = TxtMailTitle.Text.Trim(),
                Sender = TxtMailSender.Text.Trim(),
                Content = TxtMailContent.Text.Trim(),
                Recipient = Everyone() ? 0 : (int)NUDMailRecipient.Value,
                ItemList = MailItems.ToList(),
                SendTime = System.DateTime.Now
            }));
            ui.ButtonState(BtnSendMail, () => !ui.UsesOpenCommand ? UiText.Common.Save : Everyone()
                    ? UiText.Player.PrepareMailForEveryone
                    : NUDMailRecipient.Value > 0
                        ? UiText.Player.PrepareMail + "  ·  UID " + NUDMailRecipient.Value
                        : UiText.Player.EnterAValidPlayerUID,
                () => (Everyone() || RbMailSendToPlayer.Checked && NUDMailRecipient.Value > 0) &&
                    (ui.UsesOpenCommand || !string.IsNullOrWhiteSpace(TxtMailTitle.Text) &&
                        !string.IsNullOrWhiteSpace(TxtMailSender.Text) && !string.IsNullOrWhiteSpace(TxtMailContent.Text)));
            ui.Tab(TPMailList,
                Row(ListMailList),
                Row(BtnRemoveMail, BtnClearMail));
            if (single)
            {
                ui.LocalButton(BtnAddMailItem, () =>
                {
                    if (ListMailSelectableItems.SelectedItem is not string row || !ItemMap.TryToId(row, out int id)) return;
                    AddAttachment(new MailItem { ItemId = id, ItemCount = (int)NUDMailItemCount.Value, ItemLevel = 1 });
                });
            }
            ui.Tab(TPMailSelectableItemList,
                Row(TxtMailSelectableItemFilter),
                Row(ListMailSelectableItems),
                Row(LblMailItemCount, NUDMailItemCount),
                single ? Row() : Row(LblMailItemLevel, NUDMailItemLevel),
                Row(BtnAddMailItem));
            if (single)
            {
                ui.PlayerMail(TxtMailTitle, TxtMailContent, MailItems,
                    Row(LblMailTitleLabel, TxtMailTitle), Row(LblMailContentLabel), Row(TxtMailContent),
                    Row(LblMailItemsLabel), Row(ListMailItems), Row(BtnDeleteMailItem));
            }
            else ui.Section(0, UiText.Player.ComposeMail,
                Row(LblMailSenderLabel, TxtMailSender),
                Row(LblMailTitleLabel, TxtMailTitle),
                Row(LblMailContentLabel),
                Row(TxtMailContent),
                Row(LblMailItemsLabel),
                Row(ListMailItems),
                Row(BtnDeleteMailItem),
                Row(LblMailRecipientLabel, RbMailSendToAll, RbMailSendToPlayer),
                Row(NUDMailRecipient),
                Row(BtnSendMail));
            ui.Section(1, UiText.Player.AttachmentsAndMail,
                Row(TCMailRight));
        }
    }

    internal partial class PageScene
    {
        internal override ResourceListBox ResourceList => ListScenes;
    }

    internal sealed class PageTeams : BasePage
    {
        public override string Text => UiText.Teams.Title;
    }

    internal partial class PageSceneTag
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.NodeMouseClick(TvSceneTags, (sender, args) =>
            {
                if (ui.UsesOpenCommand) TvSceneTags_NodeMouseClick(sender, args);
            });
            ui.OpenCommandOnly(BtnUnlockAll, BtnResetAll, RbOnSelectedCheck, RbOnSelectedUncheck,
                ChkOnSceneSelectedEnter, RbOnDefaultSelectedCheck, RbOnDefaultSelectedUncheck);
            ui.ShowWhen(LblRightButtonClickTip, () => ui.UsesOpenCommand);
            ui.ShowWhen(LblDefaultTagTip, () => ui.UsesOpenCommand);
            ui.Section(0, UiText.Player.ScenesAndTags,
                Row(TvSceneTags));
            ui.Section(1, UiText.Player.RegularTags,
                Row(RbOnSelectedCheck, RbOnSelectedUncheck),
                Row(ChkOnSceneSelectedEnter),
                Row(LblRightButtonClickTip));
            ui.Section(1, UiText.Player.DefaultTags,
                Row(RbOnDefaultSelectedCheck, RbOnDefaultSelectedUncheck),
                Row(LblDefaultTagTip),
                Row(BtnUnlockAll, BtnResetAll));
        }
    }

    internal partial class PageSetProp
    {
        internal override void BuildEditor(PageEditor ui) => ui.PlayerEditor(Player);
    }

    internal partial class PageSettings
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.Scroll(TbWindowOpacity, TbWindowOpacity_Scroll);
            ui.Section(0, UiText.Common.Window,
                Row(ChkTopMost),
                Row(LblWindowOpacity),
                Row(TbWindowOpacity));
            ui.Section(0, UiText.Player.ConsoleAndOfflineCommands,
                Row(ChkIncludeUID, NUDUid),
                Row(LblIncludeUidTip));
        }
    }

    internal partial class PageSpawn
    {
        internal override ResourceListBox ResourceList => ListEntity;

        internal override void BuildEditor(PageEditor ui)
        {
            ui.OpenCommandOnly(LnkAMOn, LnkAMOff, BtnAtClear, BtnAtReload, BtnAttackInfuse,
                BtnAiwiReset, BtnAiwiReload, BtnAiwiClear);
            ui.LocalButton(BtnSaveSpawnLog, () =>
            {
                if (ListEntity.SelectedIndex < 0) return;
                if (TCSpawnSettings.SelectedTab == TPAttackModArgs) OnAttackModifierInputChanged(null, System.EventArgs.Empty);
                else if (TCSpawnSettings.SelectedTab == TPAttackInfusedArgs) BtnAttackInfuse_Click(null, System.EventArgs.Empty);
                else SpawnEntityInputChanged(null, System.EventArgs.Empty);
                BtnSaveSpawnLog_Click(null, System.EventArgs.Empty);
            });
            ui.Icons(ListEntity, id => GameData.Monsters[id] != ItemMap.EmptyName ? "Monster/" + id : null);
            ui.Click(LblClearSpawnLogs, LblClearSpawnLogs_Click);
            if (ui.Available.CanSpawn)
            {
                TCSpawnItems.SelectedTab = TPSpawnItems;
                TCSpawnSettings.SelectedTab = TPSpawnArgs;
                ui.Section(0, null, Row(CmbFilterEntity), Row(TxtEntityFilter), Row(ListEntity));
                ui.SpawnParameters(ListEntity, LblEntityAmount, NUDEntityAmout, LblEntityLevel, NUDEntityLevel);
                return;
            }
            ui.Tab(TPSpawnItems,
                Row(CmbFilterEntity),
                Row(TxtEntityFilter),
                Row(ListEntity));
            ui.Tab(TPSpawnRecords,
                Row(ListSpawnLogs),
                Row(BtnSaveSpawnLog, BtnRemoveSpawnLog, LblClearSpawnLogs));
            ui.Tab(TPSpawnArgs,
                Row(LblEntityAmount, NUDEntityAmout),
                Row(LblEntityLevel, NUDEntityLevel));
            ui.TabOptions(TPSpawnArgs, "SpawnPosition", UiText.Player.ChoosePosition,
                () => NUDEntityPosX.Value == 0 && NUDEntityPosY.Value == 0 && NUDEntityPosZ.Value == 0 ? "" :
                    $"X {NUDEntityPosX.Value}   Y {NUDEntityPosY.Value}   Z {NUDEntityPosZ.Value}",
                Row(NUDEntityPosX, NUDEntityPosY, NUDEntityPosZ));
            string CombatSummary()
            {
                var values = new System.Collections.Generic.List<string>();
                void Include(System.Windows.Forms.Label label, decimal value)
                    => values.Add(label.Text.TrimEnd(' ', '：', ':') + " " + value);
                if (NUDEntityMaxHp.Value > 0) Include(LblEntityMaxHp, NUDEntityMaxHp.Value);
                if (NUDEntityHp.Value == 0) values.Add(UiText.Player.InfiniteHP);
                else if (NUDEntityHp.Value > 0) Include(LblEntityHp, NUDEntityHp.Value);
                if (NUDEntityAtk.Value >= 0) Include(LblEntityAtk, NUDEntityAtk.Value);
                if (NUDEntityDef.Value >= 0) Include(LblEntityDef, NUDEntityDef.Value);
                if (ChkNoAggressiveness.Checked) values.Add(ChkNoAggressiveness.Text);
                return string.Join("  ·  ", values);
            }
            ui.TabOptions(TPSpawnArgs, "SpawnCombat", UiText.Player.CombatStats,
                CombatSummary,
                Row(LblEntityMaxHp, NUDEntityMaxHp),
                Row(LblEntityHp, NUDEntityHp),
                Row(LblInfiniteHpTip),
                Row(LblEntityAtk, NUDEntityAtk),
                Row(LblEntityDef, NUDEntityDef),
                Row(ChkNoAggressiveness));
            ui.Tab(TPAttackModArgs,
                Row(LblAMPlugin, LnkAttackModifierPlugin),
                Row(LblAMPluginIntroduction),
                Row(LnkAMOn, LnkAMOff),
                Row(LblAMPluginTip),
                Row(RbAtN, TxtAtEntityN),
                Row(RbAtE, TxtAtEntityE),
                Row(RbAtQ, TxtAtEntityQ),
                Row(BtnAtClear, BtnAtReload));
            ui.Tab(TPAttackInfusedArgs,
                Row(LblAiwiPlugin, LnkAttackInfusedWithItem),
                Row(LblAiwiCount, NUDAiwiCount),
                Row(LblAiwiRadius, NUDAiwiRadius),
                Row(LblAiwiHeight, NUDAiwiHeight),
                Row(LblAiwiSpread, NUDAiwiSpread),
                Row(LblAiwiRotate),
                Row(NUDAiwiRotateX, NUDAiwiRotateY, NUDAiwiRotateZ),
                Row(BtnAttackInfuse, BtnAiwiReset),
                Row(BtnAiwiReload, BtnAiwiClear));
            ui.Section(0, null,
                Row(TCSpawnItems));
            ui.Section(1, null,
                Row(TCSpawnSettings));
        }
    }

    internal partial class PageTasks
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.TaskPanels(ListTasks, TxtTag, DTPDelay, NUDTriggerCount, BtnAccept, BtnRemove, GetCommand);
        }
    }

    internal partial class PageWeather
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.NodeMouseClick(TvSceneWeathers, (_, e) => { if (e.Node.Level > 0) SetCommand("/weather", e.Node.Name); });
            ui.Section(0, LblPageTitle.Text,
                Row(TxtWeatherFilter),
                Row(ListFilteredWeathers),
                Row(TvSceneWeathers));
            ui.Section(1, LblClimateType.Text,
                Row(CmbClimateType),
                Row(LblClimateTip),
                Row(BtnLockWeather, BtnUnlockWeather),
                Row(LnkCheckWeather));
        }
    }

    internal partial class PageAbout
    {
        internal override void BuildEditor(PageEditor ui)
        {
            ui.AboutProject(ShowWeChatSupport);
            ui.AboutCredits();
            if (ShowWeChatSupport)
                ui.FoldedSection(0, "微信赞赏", Row(GrasscutterToolsSupport));
        }
    }
}
