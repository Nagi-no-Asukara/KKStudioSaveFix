using BepInEx.Logging;
using KKAPI;
using UnityEngine;

namespace StudioSaveFix;

public class StudioSaveFixUI : MonoBehaviour
{
    internal static Rect MainWindowRect = new (500, 40, 240, 530);
    
    public static bool UIActive;
    private static ManualLogSource Logger = StudioSaveFixPlugin.Logger;
    void Update()
    {
        if (StudioSaveFixPlugin.hotkey.Value.IsDown() && (KoikatuAPI.GetCurrentGameMode() == GameMode.Maker 
                                                          || KoikatuAPI.GetCurrentGameMode() == GameMode.Studio))
        {
            UIActive = !UIActive;
            return;
        }
        if (KoikatuAPI.GetCurrentGameMode() != GameMode.Studio && KoikatuAPI.GetCurrentGameMode() != GameMode.Maker)
            UIActive = false;
    }
    
    void OnGUI()
    {
        if (!(KoikatuAPI.GetCurrentGameMode() == GameMode.Maker || KoikatuAPI.GetCurrentGameMode() == GameMode.Studio)) return;
        if (UIActive)
        {
            MainWindowRect = GUI.Window(33361, MainWindowRect, WindowFunction, "StudioSaveFix" + StudioSaveFixPlugin.Version);
            KKAPI.Utilities.IMGUIUtils.EatInputInRect(MainWindowRect);
        }
    }

    private void WindowFunction(int windowID)
    {

        var y = 50;
        GUI.Label(new Rect(10, y, 200, 30), "StudioSaveFix");
        if (GUI.Button(new Rect(10, y += 20, 200, 30), "DeepScan"))
        {
            StudioScanTools.DeepScan();
        }
        
    }
}