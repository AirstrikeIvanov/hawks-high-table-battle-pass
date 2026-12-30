using System;
using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using KnifeController = EFT.Player.KnifeController;

namespace Hawks.HighTableBattlePass;

internal sealed class StilettoInspect : ModulePatch
{
    const string Stiletto = "e3b9c7c64cd263bdefe05461";
    static readonly int Alternate = Animator.StringToHash("HTStilettoAlt");

    protected override MethodBase GetTargetMethod() =>
        AccessTools.DeclaredMethod(
            typeof(KnifeController),
            nameof(KnifeController.ExamineWeapon),
            Type.EmptyTypes
        );

    internal static void Remote(KnifeController controller, bool alternate)
    {
        if (!controller || controller.Item?.TemplateId != Stiletto)
            return;
        var hands = controller.FirearmsAnimator;
        if (hands != null && hands.HasParameter(Alternate))
            hands.Animator?.SetBool(Alternate, alternate);
    }

    [PatchPrefix]
    static void Prefix(KnifeController __instance)
    {
        if (__instance.Item?.TemplateId != Stiletto)
            return;
        var hands = __instance.FirearmsAnimator;
        if (hands == null || !hands.HasParameter(Alternate))
            return;
        // The source selector has two valid options with weights 2 and 1.
        if (CompoundBow.IsReplica(__instance._player))
            return;
        bool alt = System.Random.Shared.Next(3) == 0;
        hands.Animator?.SetBool(Alternate, alt);
        if (__instance._player.IsYourPlayer)
            CompoundBow.SendAction(__instance._player, alt ? "StilettoAlt" : "Stiletto", 0);
    }
}
