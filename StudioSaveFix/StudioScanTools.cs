using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using Studio;

namespace StudioSaveFix;

public static class StudioScanTools
{
    public static readonly ManualLogSource Logger = StudioSaveFixPlugin.Logger;
    public static readonly Dictionary<int, ObjectCtrlInfo> StudioObjCtrl = Studio.Studio.Instance.dicObjectCtrl; 
    public static readonly Dictionary<TreeNodeObject, ObjectCtrlInfo> StudioTreeNode = Studio.Studio.Instance.dicInfo; 
    
    //ID漂移: 指的是 sceneInfo里的dict key 和 value(objInfo)的dicKey不一致的情况
    //游戏里的逻辑是依据dicKey来查询数据(Studio的objCtrl存了场景所有obj的信息)
    //但是保存的时候 却是根据sceneInfo的key保存的 把sceneInfo的dict key 改为dicKey就好了
    //用import的方式导入的话,ID漂移的情况会消失,scene Dict key变为info的dicKey
    //而且不存在studio objCtrl的obj也不会导入(猜测)
    public static void DeepScan()
    {
        var studio = Studio.Studio.Instance;
        if (studio == null) return;
        
        Logger.LogInfo($">>> [StudioScan2] 递归扫描启动 <<<");
        
        var sceneInfoDict = studio.sceneInfo.dicObject;
        
        // 收集结果的容器
        var missingInStudio = new List<ObjectInfo>();      // 有数据但没控制器
        var conflictList = new List<ObjectInfo>();         // ID 重复的物体
        var idMismatchList = new List<ObjectInfo>();       // dicKey 与字典 Key 不一致
        var idTracker = new Dictionary<int, string>();     // 用于检测重复 + 记录所有有效的 dicKey
        
        // ========== SceneInfo 递归深度扫描 ==========
        Logger.LogWarning("--- [SceneInfo 递归深度扫描] ---");
        
        // 递归遍历函数
        void ProcessNode(ObjectInfo info, int level, int expectedKey)
        {
            if (info == null) return;
            
            string indent = new string(' ', level * 4) + "|-- ";
            bool hasObjCtrl = StudioObjCtrl.TryGetValue(info.dicKey, out var objCtrl);
            string nodeName = objCtrl?.treeNodeObject?.textName ?? "No Controller";
            
            // 检查1：ID 漂移（传入的期望Key vs 实际dicKey）
            if (info.dicKey != expectedKey)
            {
                Logger.LogError($"{indent}[ID MISMATCH] 期望Key:{expectedKey} != 实际dicKey:{info.dicKey} | {nodeName}");
                idMismatchList.Add(info);
            }
            
            // 检查2：无控制器
            if (!hasObjCtrl)
            {
                Logger.LogWarning($"{indent}[MISSING CTRL] ID:{info.dicKey} | {nodeName}");
                missingInStudio.Add(info);
                return;  // 无控制器，不继续遍历子物体
            }
            
            // 检查3：ID 重复（在整个树中）
            if (idTracker.TryGetValue(info.dicKey, out string firstSource))
            {
                Logger.LogError($"{indent}[CONFLICT!] ID {info.dicKey} 重复! 当前: {nodeName}, 首次: {firstSource}");
                conflictList.Add(info);
                return;  // 重复 ID，不继续遍历
            }
            idTracker.Add(info.dicKey, nodeName);
            
            // 正常节点
            Logger.LogInfo($"{indent}[ID:{info.dicKey}] {nodeName} (Type:{objCtrl.GetType().Name})");
            
            // 递归子物体
            foreach (var child in info.GetChildren())
            {
                ProcessNode(child, level + 1, child.dicKey);
            }
        }
        
        // 从根物体开始遍历
        foreach (var kvp in sceneInfoDict)
        {
            ProcessNode(kvp.Value, 0, kvp.Key);
        }
        
        Logger.LogInfo($"--- 递归扫描结束: 缺失:{missingInStudio.Count} 冲突:{conflictList.Count} ID漂移:{idMismatchList.Count} ---");
        
        // ========== Studio 控制器扫描（幽灵检测）==========
        Logger.LogWarning("--- [Studio 控制器扫描] ---");
        
        int ghostCount = 0;
        int totalCount = 0;
        
        foreach (var kvp in StudioObjCtrl)
        {
            totalCount++;
            int key = kvp.Key;
            var ctrl = kvp.Value;
            string nodeName = ctrl.treeNodeObject?.textName ?? "Unnamed";
            
            // 检查：有控制器但没数据（幽灵）
            // idTracker 已经包含了所有数据层存在的 dicKey
            if (!idTracker.Remove(key))
            {
                ghostCount++;
                Logger.LogWarning($"👻 [Ghost] ID:{key} | Name:{nodeName} | Type:{ctrl.GetType().Name} do not exist in SceneInfo");
            }
            else
            {
                Logger.LogInfo($"✅ [Normal] ID:{key} | Name:{nodeName} | Type:{ctrl.GetType().Name}");
            }
        }

        foreach (var kvp in idTracker)
        {
            ghostCount++;
            Logger.LogWarning($"👻 [Ghost] ID:{kvp.Key} | Name:{kvp.Value}  do not have objCtrl");
        }
        Logger.LogInfo($"--- 控制器扫描结束: 总数:{totalCount} 幽灵:{ghostCount} ---");
        // ========== 汇总报告 ==========
        Logger.LogWarning("========== [扫描汇总报告] ==========");
        Logger.LogInfo($"缺失控制器(有数据无Ctrl): {missingInStudio.Count}");
        Logger.LogInfo($"ID冲突: {conflictList.Count}");
        Logger.LogInfo($"ID漂移: {idMismatchList.Count}");
        Logger.LogInfo($"有效数据节点: {idTracker.Count}");
        Logger.LogInfo($"控制器总数: {totalCount}");
        Logger.LogInfo($"幽灵控制器: {ghostCount}");
    }
        
    /// <summary>
    /// 清理场景数据：删除无控制器的孤儿物体，处理重复ID（保留最新的）
    /// </summary>
    public static void RemoveOrphanAndDuplicateData()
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
        var children = info.GetChildren();
        foreach (var child in children)
        {
            TraverseObjectInfo(child, dicCtrl, seenIds, toRemove);
        }
    }

    /// <summary>
    /// 获取 ObjectInfo 的所有子物体
    /// </summary>
    private static IEnumerable<ObjectInfo> GetChildren(this ObjectInfo info)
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