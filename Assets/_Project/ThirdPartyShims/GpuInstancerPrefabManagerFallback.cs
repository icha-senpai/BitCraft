#if !GPU_INSTANCER
using System;
using System.Collections.Generic;
using UnityEngine;

// Retain scene/prefab references and settings without running the vendor manager.
[AddComponentMenu("")]
public sealed class GpuInstancerPrefabManagerFallback : MonoBehaviour
{
    [Serializable]
    private class CameraSettings
    {
        public Camera mainCamera;
        public bool renderOnlySelectedCamera;
    }

    [Serializable]
    private class RegisteredPrefabSettings
    {
        public GpuInstancerPrefabPrototypeFallback prefabPrototype;
        public List<GpuInstancerPrefabFallback> registeredPrefabs;
    }

#pragma warning disable CS0169 // Fields are read and written by Unity serialization.
    [SerializeField, HideInInspector] private List<GpuInstancerPrefabPrototypeFallback> prototypeList;
    [SerializeField, HideInInspector] private bool autoSelectCamera;
    [SerializeField, HideInInspector] private CameraSettings cameraData;
    [SerializeField, HideInInspector] private bool useFloatingOriginHandler, applyFloatingOriginRotationAndScale;
    [SerializeField, HideInInspector] private Transform floatingOriginTransform;
    [SerializeField, HideInInspector] private bool isFrustumCulling, isOcclusionCulling;
    [SerializeField, HideInInspector] private float minCullingDistance;
    [SerializeField, HideInInspector] private List<GpuInstancerPrefabPrototypeFallback> selectedPrototypeList;
    [SerializeField, HideInInspector] private bool isPrototypeTextMode, showSceneSettingsBox, showPrototypeBox;
    [SerializeField, HideInInspector] private bool showAdvancedBox, showHelpText, showDebugBox, showGlobalValuesBox;
    [SerializeField, HideInInspector] private bool showRegisteredPrefabsBox, showPrototypesBox;
    [SerializeField, HideInInspector] private bool keepSimulationLive, updateSimulation;
    [SerializeField, HideInInspector] private LayerMask layerMask;
    [SerializeField, HideInInspector] private bool lightProbeDisabled;
    [SerializeField, HideInInspector] private List<RegisteredPrefabSettings> registeredPrefabs;
    [SerializeField, HideInInspector] private List<GameObject> prefabList;
    [SerializeField, HideInInspector] private bool enableMROnManagerDisable, enableMROnRemoveInstance;
#pragma warning restore CS0169
}
#endif
