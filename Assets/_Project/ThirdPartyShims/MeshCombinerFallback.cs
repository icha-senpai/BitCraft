#if !BITCRAFT_MESHCOMBINER
using UnityEngine;

// Keep the authoring settings; the already-baked MeshFilters render without this tool.
[AddComponentMenu("")]
public sealed class MeshCombinerFallback : MonoBehaviour
{
#pragma warning disable CS0169 // Fields are read and written by Unity serialization.
    [SerializeField, HideInInspector] private bool createMultiMaterialMesh;
    [SerializeField, HideInInspector] private bool combineInactiveChildren;
    [SerializeField, HideInInspector] private bool deactivateCombinedChildren;
    [SerializeField, HideInInspector] private bool deactivateCombinedChildrenMeshRenderers;
    [SerializeField, HideInInspector] private bool generateUVMap;
    [SerializeField, HideInInspector] private bool destroyCombinedChildren;
    [SerializeField, HideInInspector] private string folderPath;
    [SerializeField, HideInInspector] private MeshFilter[] meshFiltersToSkip;
    [SerializeField, HideInInspector] private Mesh combinedMesh;
#pragma warning restore CS0169
}
#endif
