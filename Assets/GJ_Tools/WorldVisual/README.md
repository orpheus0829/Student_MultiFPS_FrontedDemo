# Trigger 结界可视化

`TriggerVeilVisual` 为已有 Trigger Collider 补充独立渲染层，不参与物理，也不会修改来源 Collider、Layer 或 Tag。

## 使用

1. 在带有 `BoxCollider`、竖直 `CapsuleCollider` 或 `SphereCollider` 的 Trigger 物体上添加 `TriggerVeilVisual`。
2. 在 Inspector 中确认“来源 Trigger”，点击“生成 / 刷新 VeilVisual”。
3. 工具会创建子物体 `VeilVisual`，并只添加 `MeshFilter + MeshRenderer`。
4. Collider 尺寸改变后再次点击刷新。运行时用 `SetVisible(bool)` 控制显示；Transform 尺寸被脚本改变后调用 `RefreshShaderBounds()`。

也可以右键 Collider 组件标题，选择“添加或刷新 Trigger 结界可视化”。

BoxCollider 使用保存到 `Assets/Resource/Effects/TriggerVeil/Meshes` 的无顶底方筒 Mesh；CapsuleCollider 和 SphereCollider 使用 Unity 内置基础 Mesh。默认材质保存在 `Assets/Resource/Effects/TriggerVeil/M_TriggerVeil.mat`。

## 弹性绳与固定出绳曲线

运行时代码位于 `Runtime/ElasticTetherSettings.cs`、`Runtime/ElasticTetherSolver.cs` 和 `Runtime/ElasticTetherCurve.cs`。这些工具仅接收位置、方向、重力和绳索参数，不依赖角色、武器或挂件数据。

`ElasticTetherSolver.Reset` 将自由端复位至静止位置，`ResetCollapsed` 从收拢状态开始，`Step` 推进弹性、阻尼和摆动约束。根部有固定段时，由调用方将自由段起点设在固定段出口，传入剩余绳长；工具不会修改调用方的业务数据。

`ElasticTetherCurve.Fill` 将根部直线段与自由曲线写入已有的点数组；`Evaluate` 可单独求自由曲线上的位置。自由曲线在出口保留指定方向的切线，重力下垂不会破坏出口方向。调用方负责渲染器与球形绳座的资源、尺寸和显隐。

## 圆截面路径渲染

`Runtime/TubePathRenderer.cs` 将世界坐标路径渲染为有实体圆截面的管状 Mesh，默认截面十二边，使用平滑径向法线，两端封口。工具只添加 `MeshFilter + MeshRenderer`，不创建碰撞器，也不依赖弹性绳求解器或挂件业务。

- `SetPositions(Vector3[] worldPositions)` 更新世界路径；输入点保存在组件内，调用方可以立即复用原数组。
- `Width` 为世界直径，父级旋转与非均匀缩放不会改变截面直径；`RadialSegments` 可在三至三十二边间调整。
- `SharedMaterial` 使用已有材质，`Color` 通过属性块设置 `_BaseColor` 和 `_Color`，不会实例化材质。需要圆管侧面明暗时使用受光材质。
- `SetVisible(bool)` 只控制 `MeshRenderer`，不改变物体激活状态；组件禁用时隐藏，重新启用时恢复所请求的显隐状态。
- `PositionCount` 与 `GetPosition(int)` 返回原始输入点；重合点仅在生成网格时去除。全部点重合、路径不足两点或直径为零时不生成可见几何。
- `Mesh`、`MeshRenderer` 提供只读检查入口；`Clear()` 清除路径和几何。

网格使用平行输运截面减少路径扭转；接近完全折返的位置分段封口，避免退化切线。点、顶点、法线、UV 和索引缓冲复用，只有首次使用、路径增长超出容量或截面边数改变时扩容；缩短路径会移除旧顶点和索引。世界路径在宿主 Transform 改变时自动重新转换到局部坐标，法线按对应的矩阵变换。工具支持编辑模式预览，拥有并在销毁时释放生成的临时 Mesh。
