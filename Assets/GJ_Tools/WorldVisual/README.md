# Trigger 结界可视化

`TriggerVeilVisual` 为已有 Trigger Collider 补充独立渲染层，不参与物理，也不会修改来源 Collider、Layer 或 Tag。

## 使用

1. 在带有 `BoxCollider`、竖直 `CapsuleCollider` 或 `SphereCollider` 的 Trigger 物体上添加 `TriggerVeilVisual`。
2. 在 Inspector 中确认“来源 Trigger”，点击“生成 / 刷新 VeilVisual”。
3. 工具会创建子物体 `VeilVisual`，并只添加 `MeshFilter + MeshRenderer`。
4. Collider 尺寸改变后再次点击刷新。运行时用 `SetVisible(bool)` 控制显示；Transform 尺寸被脚本改变后调用 `RefreshShaderBounds()`。

也可以右键 Collider 组件标题，选择“添加或刷新 Trigger 结界可视化”。

BoxCollider 使用保存到 `Assets/Resource/Effects/TriggerVeil/Meshes` 的无顶底方筒 Mesh；CapsuleCollider 和 SphereCollider 使用 Unity 内置基础 Mesh。默认材质保存在 `Assets/Resource/Effects/TriggerVeil/M_TriggerVeil.mat`。
