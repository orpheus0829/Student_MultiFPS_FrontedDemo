using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

public static class MatchReplayWorldPath
{
    public static string Create(Transform target)
    {
        List<string> segments = new List<string>();
        for (Transform current = target; current; current = current.parent)
        {
            if (GameplaySimulation.IsExcludedWorldObject(current.gameObject))
            {
                return string.Empty;
            }
            int ordinal = 0;
            int siblingIndex = current.GetSiblingIndex();
            if (current.parent)
            {
                for (int i = 0; i < siblingIndex; i++)
                {
                    Transform sibling = current.parent.GetChild(i);
                    if (string.Equals(sibling.name, current.name, StringComparison.Ordinal) &&
                        !GameplaySimulation.IsExcludedWorldObject(sibling.gameObject))
                    {
                        ordinal++;
                    }
                }
            }
            else
            {
                GameObject[] roots = current.gameObject.scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject sibling = roots[i];
                    if (sibling.transform.GetSiblingIndex() < siblingIndex &&
                        string.Equals(sibling.name, current.name, StringComparison.Ordinal) &&
                        !GameplaySimulation.IsExcludedWorldObject(sibling))
                    {
                        ordinal++;
                    }
                }
            }
            segments.Add(Uri.EscapeDataString(current.name) + ":" +
                ordinal.ToString(CultureInfo.InvariantCulture));
        }
        segments.Reverse();
        return string.Join("/", segments);
    }
}
