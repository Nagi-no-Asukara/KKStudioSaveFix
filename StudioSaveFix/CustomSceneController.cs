using System.Collections.Generic;
using BepInEx.Logging;
using KKAPI.Studio.SaveLoad;
using KKAPI.Utilities;
using KKS_API_DOC;
using Studio;

public class MiunaSceneController : SceneCustomFunctionController
{

    public static ManualLogSource Logger = StudioSaveFixPlugin.Logger;
    protected override void OnSceneLoad(SceneOperationKind operation,
        ReadOnlyDictionary<int, ObjectCtrlInfo> loadedItems)
    {
        Logger.LogWarning($"SceneOperation: {operation}");
    }

    
    protected override void OnSceneSave()
    {
        Logger.LogWarning($"On SceneSave");
    }

    
}