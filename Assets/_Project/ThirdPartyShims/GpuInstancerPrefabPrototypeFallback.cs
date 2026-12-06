#if !GPU_INSTANCER
using System;
using UnityEngine;

// Data only. No registration, renderer changes, or GPU Instancer runtime behavior.
public sealed class GpuInstancerPrefabPrototypeFallback : ScriptableObject
{
    [Serializable]
    private class BillboardSettings
    {
        public int billboardQuality, atlasResolution, frameCount;
        public bool replaceLODCullWithBillboard, isOverridingOriginalCutoff;
        public float cutoffOverride, billboardBrightness, billboardDistance, quadSize, yPivotOffset;
        public Texture2D albedoAtlasTexture, normalAtlasTexture;
        public bool customBillboardInLODGroup, useCustomBillboard;
        public Mesh customBillboardMesh;
        public Material customBillboardMaterial;
        public bool isBillboardShadowCasting, billboardFaceCamPos, isBeingDeleted;
        public float normalStrength;
    }

    [Serializable]
    private class RigidbodySettings
    {
        public bool useGravity;
        public float angularDrag, mass;
        public RigidbodyConstraints constraints;
        public float drag;
        public bool isKinematic;
        public RigidbodyInterpolation interpolation;
    }

#pragma warning disable CS0169 // Fields are read and written by Unity serialization.
    [SerializeField, HideInInspector] private GameObject prefabObject;
    [SerializeField, HideInInspector] private bool isShadowCasting, useCustomShadowDistance;
    [SerializeField, HideInInspector] private float shadowDistance;
    [SerializeField, HideInInspector] private float[] shadowLODMap;
    [SerializeField, HideInInspector] private bool useOriginalShaderForShadow, cullShadows;
    [SerializeField, HideInInspector] private float minDistance, maxDistance;
    [SerializeField, HideInInspector] private bool isFrustumCulling, isOcclusionCulling;
    [SerializeField, HideInInspector] private float frustumOffset, minCullingDistance, occlusionOffset;
    [SerializeField, HideInInspector] private int occlusionAccuracy;
    [SerializeField, HideInInspector] private Vector3 boundsOffset;
    [SerializeField, HideInInspector] private bool isLODCrossFade, isLODCrossFadeAnimate;
    [SerializeField, HideInInspector] private float lodFadeTransitionWidth, lodBiasAdjustment;
    [SerializeField, HideInInspector] private BillboardSettings billboard;
    [SerializeField, HideInInspector] private bool isBillboardDisabled, useGeneratedBillboard, checkedForBillboardExtensions;
    [SerializeField, HideInInspector] private bool autoUpdateTransformData;
    [SerializeField, HideInInspector] private int treeType;
    [SerializeField, HideInInspector] private string warningText;
    [SerializeField, HideInInspector] private Shader warningShader;
    [SerializeField, HideInInspector] private bool enableRuntimeModifications, startWithRigidBody, addRemoveInstancesAtRuntime;
    [SerializeField, HideInInspector] private int extraBufferSize;
    [SerializeField, HideInInspector] private bool addRuntimeHandlerScript, hasRigidBody;
    [SerializeField, HideInInspector] private RigidbodySettings rigidbodyData;
    [SerializeField, HideInInspector] private bool meshRenderersDisabled, isTransformsSerialized;
    [SerializeField, HideInInspector] private TextAsset serializedTransformData;
    [SerializeField, HideInInspector] private int serializedTransformDataCount;
    [SerializeField, HideInInspector] private Vector4 distanceDensityParameters;
    [SerializeField, HideInInspector] private float distanceDensityFarFraction;
#pragma warning restore CS0169
}
#endif
