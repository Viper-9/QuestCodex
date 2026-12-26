using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using BepInEx.Unity.IL2CPP.Configuration;
using SPTushonka.Common.Http;
using UnityEngine;

namespace QuestCodex.Overlay;

/// <summary>
/// Opens QuestCodex from inside the game in the default browser. The server mod and web app know nothing about this.
/// </summary>
// The Anvil-WebOverlay window is commented out until that library supports SPT 5.0. To bring it back, uncomment the
// WebOverlayGate lines here, WebOverlayGate.cs and the reference in the csproj.
[BepInPlugin("com.viper.questcodex","QuestCodex Overlay", BuildInfo.Version)]
// [BepInDependency(WebOverlayGate.LibraryGuid, BepInDependency.DependencyFlags.SoftDependency)]
public class OverlayPlugin : BasePlugin
{
    internal static ConfigEntry<KeyboardShortcut> Hotkey = null!;
    // internal static BepInEx.Logging.ManualLogSource Logger = null!;

    public override void Load()
    {
        Hotkey = Config.Bind("General", "Open QuestCodex", new KeyboardShortcut(KeyCode.F4),
            "Opens QuestCodex in the default browser.");
        // Logger = Log;
        // Close keys are fixed when the window is created, so a new hotkey needs a new window.
        // Hotkey.SettingChanged += (_, _) => WebOverlayGate.Shutdown();
        AddComponent<HotkeyListener>();
    }
}

/// <summary>Polls the hotkey every frame. IL2CPP plugins get no Update of their own.</summary>
public class HotkeyListener : MonoBehaviour
{
    public HotkeyListener(IntPtr pointer) : base(pointer)
    {
    }

    private void Update()
    {
        // Polled by hand: KeyboardShortcut.IsDown blocks while any other key is held, walking included.
        KeyboardShortcut hotkey = OverlayPlugin.Hotkey.Value;
        if (hotkey.MainKey == KeyCode.None || !Input.GetKeyDown(hotkey.MainKey))
            return;
        foreach (KeyCode modifier in hotkey.Modifiers)
        {
            if (!Input.GetKey(modifier))
                return;
        }

        string url = RequestHandler.Host.TrimEnd('/') + "/questcodex/";
        // if (!WebOverlayGate.Toggle(url, hotkey, OverlayPlugin.Logger.LogWarning))
        Application.OpenURL(url);
    }

    // private void OnDestroy()
    // {
    //     WebOverlayGate.Shutdown();
    // }
}
