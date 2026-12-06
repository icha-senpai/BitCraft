#if !GPU_INSTANCER
using UnityEngine;

// Preserve the prefab marker without taking over rendering from the built-in fallback.
[AddComponentMenu("")]
public sealed class GpuInstancerPrefabFallback : MonoBehaviour
{
    [HideInInspector] public ScriptableObject prefabPrototype;
}
#endif
