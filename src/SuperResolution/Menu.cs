using BepInEx;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;
internal static class SRMenu
{
    static Dropdown mode, sharp;
    static Text label;
    static readonly string[] names = {
        "Native", "FSR 1 Custom 85%", "FSR 1 Ultra Quality 77%", "FSR 1 Quality 67%"
    };
    internal static void Install(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(RFOptVideoMenu), "Inject"),
                postfix: new HarmonyMethod(typeof(SRMenu), "Add"));
    }
    static void Add()
    {
        if (mode || !Options.instance)
            return;
        var s = SuperResolution.Instance;
        foreach (var template in Options.instance.GetComponentsInChildren<OptionDropdown>(true))
        {
            if ((int)template.id != 0 || !template.enabled)
                continue;
            var clone = AccessTools.Method(typeof(RFOptVideoMenu), "CloneRow");
            mode = (Dropdown)clone.Invoke(null, new object[] { template, "Super Resolution", names, s.mode.Value });
            if (!mode)
                return;
            label = mode.transform.parent.GetComponent<Text>();
            mode.onValueChanged = new Dropdown.DropdownEvent();
            mode.onValueChanged.AddListener(delegate(int n) { s.mode.Value = n; });
            string[] levels = new string[21];
            for (int i = 0; i < levels.Length; i++)
                levels[i] = (5 * i).ToString() + "%";
            sharp =
                (Dropdown)clone.Invoke(null, new object[] { template, "FSR Sharpness", levels,
                                                            Mathf.Clamp(Mathf.RoundToInt(s.sharp.Value / 5f), 0, 20) });
            if (sharp)
            {
                sharp.onValueChanged = new Dropdown.DropdownEvent();
                sharp.onValueChanged.AddListener(delegate(int n) { s.sharp.Value = n * 5; });
            }
            break;
        }
    }
    internal static void Refresh(SuperResolution s)
    {
        if (label && label.isActiveAndEnabled)
        {
            string text = "Super Resolution  " + s.status;
            if (label.text != text)
                label.text = text;
        }
        if (sharp && sharp.gameObject.activeInHierarchy)
            sharp.interactable = s.mode.Value >= 1 && s.mode.Value <= 3;
    }
}
