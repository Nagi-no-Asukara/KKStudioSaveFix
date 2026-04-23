using System;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Configuration;
using HarmonyLib;
using HarmonyLib.Public.Patching;
using KKAPI;
using KKAPI.Chara;
using KKAPI.Maker;
using KKAPI.Studio;
using KKAPI.Studio.SaveLoad;
using UnityEngine;

namespace StudioSaveFix;

[BepInPlugin(GUID, PluginName, Version)]
[BepInDependency(KoikatuAPI.GUID, KoikatuAPI.VersionConst)]
public class StudioSaveFixPlugin : BaseUnityPlugin
{

    public const string PluginName = "StudioSaveFixPlugin";
    public const string GUID = "org.miuna.plugins.StudioSaveFixPlugin";
    public const string Version = "1.0.0";
    internal new static ManualLogSource Logger;

    public static ConfigEntry<KeyboardShortcut> hotkey;

    public static StudioSaveFixUI UI;
    
    public void Awake()
    {
        Logger = base.Logger;
        StudioSaveLoadApi.RegisterExtraBehaviour<CustomSceneController>(GUID);
        UI = this.GetOrAddComponent<StudioSaveFixUI>();
        KeyboardShortcut defaultShortcut = new KeyboardShortcut(KeyCode.S, KeyCode.LeftAlt);
        hotkey = Config.Bind("StudioSaveFix", "Hotkey", defaultShortcut, "Press this key to open the UI");
    }

}