using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Hawks.HighTableBattlePass;

internal static partial class CompoundBow
{
    sealed class BowReloadMode : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.PropertyGetter(typeof(Weapon), "ReloadMode");

        [PatchPrefix]
        static bool Prefix(Weapon __instance, ref Weapon.EReloadMode __result)
        {
            if (__instance.TemplateId != Bow)
                return true;
            foreach (var slot in __instance.Slots)
                if (slot.ContainedItem?.TemplateId == "53e1102880c1ff94caf4d74e")
                {
                    __result = Weapon.EReloadMode.ExternalMagazine;
                    return false;
                }
            return true;
        }
    }

    // Block only AI gun reports. Keep audio playback, impacts and movement independent.
    static bool AllowReport(Player player, AISoundType kind) =>
        (kind != AISoundType.gun && kind != AISoundType.silencedGun)
        || player?.HandsController?.Item?.TemplateId != Bow;

    sealed class BowAIReport : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(AIData), "TryPlayShootSound");

        [PatchPrefix]
        static bool Prefix(Player __0, AISoundType __2) => AllowReport(__0, __2);
    }

    sealed class BowAIEvent : ModulePatch
    {
        protected override MethodBase GetTargetMethod() =>
            AccessTools.Method(typeof(BotHearingSensor), "OnSoundPlayed");

        [PatchPrefix]
        static bool Prefix(IPlayer __0, AISoundType __3) =>
            __3 == AISoundType.step || AllowReport(__0?.TryCast<Player>(), __3);
    }
}
