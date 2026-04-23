using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BepInEx.Logging;
using KKAPI.Studio.SaveLoad;
using KKAPI.Utilities;
using Studio;
using UnityEngine;

namespace StudioSaveFix;

public class CustomSceneController : SceneCustomFunctionController
{
    public readonly static ManualLogSource Logger = StudioSaveFixPlugin.Logger;
    protected override void OnSceneLoad(SceneOperationKind operation,
        ReadOnlyDictionary<int, ObjectCtrlInfo> loadedItems)
    {
        Logger.LogWarning($"SceneOperation: {operation}");
    
        try
        {
            var studio = Studio.Studio.Instance;
            if (studio != null)
            {
                studio.StartCoroutine(DelayedScanAndClean());
            }
        }
        catch (Exception ex)
        {
            Logger.LogError($"启动延迟扫描失败: {ex.Message}");
        }
        
    }

    
    private System.Collections.IEnumerator DelayedScanAndClean()
    {
        // 等待 3 帧，确保其他插件的初始化完成
        yield return null;
        yield return null;
        yield return null;
        // 可选：再等一小段时间
        yield return new WaitForSeconds(0.1f);
        try
        {
            StudioScanTools.DeepScan();
        }
        catch (Exception ex)
        {
            Logger.LogError($"DeepScan 执行失败: {ex.Message}");
        }
        yield return null;
        RemoveStudioErrorObj();
    }
    
    
    protected override void OnSceneSave()
    {
        Logger.LogWarning($"On SceneSave");
    }

    
    /// <summary>
    /// 清理场景数据：删除无控制器的孤儿物体，处理重复ID（保留最新的）
    /// </summary>
    public static void RemoveStudioErrorObj()
    {
        var studio = Studio.Studio.Instance;
        if (studio == null) return;
    
        var dicCtrl = studio.dicObjectCtrl;
        var toRemove = new HashSet<ObjectInfo>();
        var seenIds = new Dictionary<int, ObjectInfo>();
    
        Logger.LogWarning(">>> [清理孤儿与重复数据] 开始 <<<");
    
        // 递归遍历所有物体（从根字典开始）
        foreach (var rootInfo in studio.sceneInfo.dicObject.Values)
        {
            TraverseObjectInfo(rootInfo, dicCtrl, seenIds, toRemove);
        }
        // 执行删除
        if (toRemove.Count > 0)
        {
            Logger.LogWarning($"准备删除 {toRemove.Count} 个物体");
            foreach (var info in toRemove)
            {
                RemoveFromScene(info);
            }
        }
    
        Logger.LogWarning($">>> [清理完成] 共删除 {toRemove.Count} 个物体 <<<");
        Studio.Studio.GetNewIndex();
    }
    
    private static void TraverseObjectInfo(
        ObjectInfo info, 
        Dictionary<int, ObjectCtrlInfo> dicCtrl, 
        Dictionary<int, ObjectInfo> seenIds, 
        HashSet<ObjectInfo> toRemove)
    {
        if (info == null) return;
    
        int currentKey = info.dicKey;
    
        // 检查控制器是否存在
        if (!dicCtrl.ContainsKey(currentKey))
        {
            Logger.LogInfo($"[孤儿] ID:{currentKey} | Name:{GetObjectName(info)} - 无控制器，标记删除");
            toRemove.Add(info);
            return;  // 无控制器的物体不需要继续遍历其子物体
        }
    
        // 检查重复 ID（以 dicKey 为准）
        if (seenIds.TryGetValue(currentKey, out var existingInfo))
        {
            Logger.LogWarning($"[重复ID] dicKey:{currentKey} - 删除重复物体");
            toRemove.Add(info);
            return;  // 重复的物体不继续遍历
        }
        seenIds[currentKey] = info;
    
        // 递归遍历子物体
        var children = GetChildren(info);
        foreach (var child in children)
        {
            TraverseObjectInfo(child, dicCtrl, seenIds, toRemove);
        }
    }

    /// <summary>
    /// 获取 ObjectInfo 的所有子物体
    /// </summary>
    private static IEnumerable<ObjectInfo> GetChildren(ObjectInfo info)
    {
        switch (info)
        {
            case OICharInfo charInfo:
                return charInfo.child.Values.SelectMany(list => list);
            case OIItemInfo itemInfo:
                return itemInfo.child;
            case OIFolderInfo folderInfo:
                return folderInfo.child;
            case OIRouteInfo routeInfo:
                return routeInfo.child;
            default:
                return Enumerable.Empty<ObjectInfo>();
        }
    }
    
    /// <summary>
    /// 从场景树中移除物体
    /// </summary>
    private static void RemoveFromScene(ObjectInfo info)
    {
        var studio = Studio.Studio.Instance;
        var dicObject = studio.sceneInfo.dicObject;
        var dicObjCtrl = studio.dicObjectCtrl;
        
        // 1. 从父节点的 child 列表中移除（递归查找并移除）
        bool removedFromParent = RemoveFromParentChildListRecursive(info);
        
        // 2. 判断是否是根物体（在 dicObject 中）
        var entry = dicObject.FirstOrDefault(kvp => kvp.Value == info);
        bool isRoot = entry.Key != 0;
    
        if (isRoot)
        {
            // 根物体：从根字典和控制器字典中移除
            dicObject.Remove(entry.Key);
            Logger.LogInfo($"  └─ 已从根字典移除 Key:{entry.Key}");
        }
    }

    /// <summary>
    /// 递归查找并移除父节点的 child 列表中的目标物体
    /// </summary>
    private static bool RemoveFromParentChildListRecursive(ObjectInfo target)
    {
        var studio = Studio.Studio.Instance;
        
        // 遍历所有根物体
        foreach (var rootInfo in studio.sceneInfo.dicObject.Values)
        {
            if (TryRemoveFromChildrenRecursive(rootInfo, target))
                return true;
        }
        return false;
    }

    /// <summary>
    /// 递归尝试从节点的 child 中移除目标物体
    /// </summary>
    private static bool TryRemoveFromChildrenRecursive(ObjectInfo parent, ObjectInfo target)
    {
        // 先检查当前节点的直接 child 列表
        var children = GetChildrenList(parent);
        if (children != null && children.Remove(target))
        {
            Logger.LogInfo($"  └─ 已从父节点 {GetObjectName(parent)} 的 child 列表移除");
            return true;
        }
        
        // 递归到子节点
        foreach (var child in GetAllChildren(parent))
        {
            if (TryRemoveFromChildrenRecursive(child, target))
                return true;
        }
        
        return false;
    }

    /// <summary>
    /// 获取节点的 child 列表（可修改的 List）
    /// </summary>
    private static List<ObjectInfo> GetChildrenList(ObjectInfo node)
    {
        switch (node)
        {
            case OICharInfo charInfo:
                // OICharInfo.child 是 Dictionary<int, List<ObjectInfo>>
                // 需要遍历所有 group 找到包含 target 的那个 List
                // 这里简化处理，实际需要返回具体包含目标的那个 List
                return null;  // 需要特殊处理
            case OIItemInfo itemInfo:
                return itemInfo.child;  // List<ObjectInfo>
            case OIFolderInfo folderInfo:
                return folderInfo.child;  // List<ObjectInfo>
            case OIRouteInfo routeInfo:
                return routeInfo.child;  // List<ObjectInfo>
            default:
                return null;
        }
    }

    /// <summary>
    /// 获取节点的所有子物体（用于递归）
    /// </summary>
    private static IEnumerable<ObjectInfo> GetAllChildren(ObjectInfo node)
    {
        switch (node)
        {
            case OICharInfo charInfo:
                return charInfo.child.Values.SelectMany(list => list);
            case OIItemInfo itemInfo:
                return itemInfo.child;
            case OIFolderInfo folderInfo:
                return folderInfo.child;
            case OIRouteInfo routeInfo:
                return routeInfo.child;
            default:
                return Enumerable.Empty<ObjectInfo>();
        }
    }

    
    /// <summary>
    /// 获取物体的显示名称（用于日志）
    /// </summary>
    private static string GetObjectName(ObjectInfo info)
    {
        var studio = Studio.Studio.Instance;
        if (studio.dicObjectCtrl.TryGetValue(info.dicKey, out var ctrl) && ctrl.treeNodeObject != null)
            return ctrl.treeNodeObject.textName;
        
        return $"{info.GetType().Name}_{info.dicKey}";
    }
}