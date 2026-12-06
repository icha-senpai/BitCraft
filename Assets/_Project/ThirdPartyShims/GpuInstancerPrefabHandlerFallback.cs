#if !GPU_INSTANCER
using UnityEngine;

// Preserve the runtime-handler reference on paving without registering instances.
[AddComponentMenu("")]
public sealed class GpuInstancerPrefabHandlerFallback : MonoBehaviour
{
    [HideInInspector] public GpuInstancerPrefabFallback gpuiPrefab;
}
#endif
