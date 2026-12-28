using System;
using System.IO;
using UnityEngine;

namespace Hawks.HighTableBattlePass;

internal static class BowGlass
{
    static Material glass;
    static bool failed;

    internal static Material Layer(Material original)
    {
        if (glass)
            return glass;
        if (failed)
            return original;
        AssetBundle bundle = null;
        try
        {
            using var input = typeof(BowGlass).Assembly.GetManifestResourceStream("ht_frameless");
            using var ms = new MemoryStream();
            input.CopyTo(ms);
            bundle = AssetBundle.LoadFromMemory(ms.ToArray());
            var shader = bundle.LoadAsset("assets/frameless.shader").Cast<Shader>();
            if (!shader || !shader.isSupported)
                throw new InvalidOperationException("Frameless shader unavailable");
            glass = new Material(shader)
            {
                name = "HT Frameless Edge",
                hideFlags = HideFlags.HideAndDontSave,
            };
            return glass;
        }
        catch (Exception ex)
        {
            failed = true;
            CompoundBow.ReportSight("Frameless glass failed: " + ex);
            return original;
        }
        finally
        {
            if (bundle)
                bundle.Unload(false);
        }
    }

    internal static void Preview(GameObject model)
    {
        if (!model.name.StartsWith("ht_compound_") && !model.name.StartsWith("ht_bow_opticrx"))
            return;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
        {
            if (!r.name.StartsWith("ht_bow_opticrx_LOD", StringComparison.Ordinal))
                continue;
            var a = r.sharedMaterials;
            if (a.Length != 3 || !a[2] || !a[2].name.StartsWith("scope_all_walther_mrs_LOD0_glass"))
                continue;
            a[1] = Layer(a[2]);
            r.sharedMaterials = a;
        }
    }
}
