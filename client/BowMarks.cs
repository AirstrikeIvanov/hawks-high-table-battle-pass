using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hawks.HighTableBattlePass;

internal sealed partial class BowRig
{
    Mesh[] marks;
    Material[] inks;
    GameObject[] panels;

    void CreateMarks()
    {
        var shader = Shader.Find("Sprites/Default");
        if (!shader)
            shader = Shader.Find("Unlit/Transparent");
        if (!shader)
            throw new InvalidOperationException("Bow reticle shader unavailable");
        if (!rx8Mark)
            rx8Mark = ReadMark("rx8");
        marks = new Mesh[1];
        inks = new Material[1];
        panels = new GameObject[1];
        var ink = inks[0] = new Material(shader) { renderQueue = 3994, mainTexture = rx8Mark };
        ink.color = new Color(1f, .14f, .05f, 1);
        var mesh = marks[0] = AddDisplay("HT Bow reticle 0", ink, out panels[0]);
        const float h = .0172f;
        mesh.vertices = new Vector3[]
        {
            new(-h, 0, -h),
            new(h, 0, -h),
            new(h, 0, h),
            new(-h, 0, h),
        };
        mesh.uv = new Vector2[] { new(0, 0), new(1, 0), new(1, 1), new(0, 1) };
        mesh.triangles = new int[] { 0, 2, 1, 0, 3, 2 };
        panels[0].transform.localPosition = new Vector3(center.x, -.0494f, center.z);
        panels[0].SetActive(false);
    }

    void ShowMarks(bool show)
    {
        if (panels == null)
            return;
        foreach (var panel in panels)
            if (panel && panel.activeSelf != show)
                panel.SetActive(show);
    }

    void DisposeMarks()
    {
        if (marks == null)
            return;
        foreach (var mesh in marks)
            if (mesh)
                Object.Destroy(mesh);
        foreach (var ink in inks)
            if (ink)
                Object.Destroy(ink);
    }
}
