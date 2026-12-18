using CuteSakikoMod.CuteSakikoModCode.Systems.Skin.Core;
using CuteSakikoMod.CuteSakikoModCode.Systems.Skin.Ui;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;

namespace CuteSakikoMod.CuteSakikoModCode.Patches.Skin;

[HarmonyPatch(typeof(NCharacterSelectScreen), nameof(NCharacterSelectScreen.SelectCharacter))]
public static class SkinSelectCharacterPatch
{
#if STS2_AT_LEAST_0_113_0
    // 0.113：SelectCharacter(NCharacterSelectButton) —— characterModel 参数被删，
    //      角色模型改从按钮的 Character 属性取
    private static void Postfix(NCharacterSelectButton charSelectButton)
    {
        var characterModel = charSelectButton.Character;
#else
    private static void Postfix(CharacterModel characterModel)
    {
#endif
        var type = characterModel.GetType();
        var hasSkins = CharacterSkinRegistry.HasSkins(type);
        SkinUiContext.SetCurrentCharacter(hasSkins ? type : null);
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), nameof(NCharacterSelectScreen.OnSubmenuOpened))]
public static class SkinSubmenuOpenedPatch
{
    private static void Postfix(NCharacterSelectScreen __instance)
    {
        var lobby = __instance.Lobby;
        if (lobby == null)
        {
            SkinUiContext.SetCurrentCharacter(null);
            return;
        }

        // 进入角色选择界面：按大厅数据同步；无本机数据时保留已有本地选择，不清表。
        SkinResolver.SyncFromLobby(lobby, true);

        var type = lobby.LocalPlayer.character?.GetType();
        var hasSkins = type != null && CharacterSkinRegistry.HasSkins(type);
        SkinUiContext.SetCurrentCharacter(hasSkins ? type : null);

        // ★ SetCurrentCharacter 在类型未变时会提前返回、不派发事件；而 SyncFromLobby 可能
        //   刚刚改写/保留了本机预设，必须强制刷新一次卡组名与卡池标签，避免标签是旧值、
        //   开局却读新值（用户报的「显示 Mortis、进局小睦」）。
        if (hasSkins)
            SkinSystemEvents.RaiseDeckPresetChanged(type!);
    }
}
