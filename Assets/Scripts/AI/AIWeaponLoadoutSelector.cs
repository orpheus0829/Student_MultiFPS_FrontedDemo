using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

public static class AIWeaponLoadoutSelector
{
    private const string CatalogResourceId = "weapon.catalog";

    public static async Task<bool> ConfigureRandomAsync(
        PlayerWeaponInventoryCtrl inventory)
    {
        if (!inventory)
        {
            return false;
        }

        ResourceMgr resources = ResourceMgr.instance;
        WeaponCatalogSO catalog = null;
        List<string> primaryResourceIds = new List<string>();
        List<string> sidearmResourceIds = new List<string>();
        try
        {
            catalog = await resources.LoadAsync<WeaponCatalogSO>(CatalogResourceId);
            if (!catalog)
            {
                return false;
            }

            await SortCatalogAsync(
                resources,
                catalog.WeaponResourceIds,
                primaryResourceIds,
                sidearmResourceIds);
            if (!inventory || primaryResourceIds.Count == 0 ||
                sidearmResourceIds.Count == 0)
            {
                return false;
            }

            string primaryResourceId = primaryResourceIds[
                UnityEngine.Random.Range(0, primaryResourceIds.Count)];
            string sidearmResourceId = sidearmResourceIds[
                UnityEngine.Random.Range(0, sidearmResourceIds.Count)];
            return await inventory.ConfigureLoadoutAsync(
                primaryResourceId,
                sidearmResourceId);
        }
        catch (Exception exception)
        {
            if (inventory)
            {
                Debug.LogWarning(
                    $"{inventory.name} 随机生成 AI 战备失败：{exception.Message}",
                    inventory);
            }
            return false;
        }
        finally
        {
            if (catalog)
            {
                resources.Release<WeaponCatalogSO>(CatalogResourceId);
            }
        }
    }

    private static async Task SortCatalogAsync(
        ResourceMgr resources,
        IReadOnlyList<string> resourceIds,
        List<string> primaryResourceIds,
        List<string> sidearmResourceIds)
    {
        for (int i = 0; i < resourceIds.Count; i++)
        {
            string resourceId = resourceIds[i];
            WeaponDefinitionSO weaponData = null;
            try
            {
                weaponData = await resources.LoadAsync<WeaponDefinitionSO>(resourceId);
                if (!weaponData || weaponData.Basic.Category == WeaponCategory.Melee)
                {
                    continue;
                }

                if (PlayerWeaponInventoryCtrl.IsSidearmCategory(
                        weaponData.Basic.Category))
                {
                    sidearmResourceIds.Add(resourceId);
                }
                else
                {
                    primaryResourceIds.Add(resourceId);
                }
            }
            finally
            {
                if (weaponData)
                {
                    resources.Release<WeaponDefinitionSO>(resourceId);
                }
            }
        }
    }
}
