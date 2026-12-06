using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BitCraft;
using BitCraft.Spacetime;
#if BITCRAFT_LINEWORK
using Linework.Common.Attributes;
using Linework.WideOutline;
#endif
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Serialization;

public interface IOutline
{
    Renderer[] GetRenderers();
    public bool OutlineRendersThroughGeometry { get; }
}

public class OutlineManager : MonoBehaviour
{
    struct HighlightLookupEntry
    {
        public Renderer Renderer;
        public int OutlineLayer;
        public uint OriginalRenderMask;
    }

    // Both the open URP pass and optional Linework use these rendering layers.
#if BITCRAFT_LINEWORK
    [SerializeField] [RenderingLayerMask] private uint outlineLayer;
    [FormerlySerializedAs("submergedOutlineLayer")]
    [SerializeField] [RenderingLayerMask] private uint noDepthTestOutlineLayer;
    [SerializeField] private WideOutlineSettings outlineSettings;
#else
    [SerializeField] private uint outlineLayer;
    [FormerlySerializedAs("submergedOutlineLayer")]
    [SerializeField] private uint noDepthTestOutlineLayer;
#endif
    [SerializeField] private Color greenColor;
    [SerializeField] private Color orangeColor;
    [SerializeField] private Color redColor;
    [SerializeField] private Color blueColor;

    public enum OutlineMode
    {
        Green,
        Orange,
        Red,
        Blue,
    }

    private static OutlineManager _instance;
    private static int _outlineLayer;
    private static int _noDepthTestOutlineLayer;
    private static List<IOutline> _currentOutlines;
    private static bool _highlightEnabled;
    private static OutlineMode _currentOutlineMode;
    private static readonly List<HighlightLookupEntry> HighlightLookupEntries = new();
    private static readonly int OutlineColorGlobalPropId = Shader.PropertyToID("_BitcraftOutlineColor");

    public static void SetOutline(OutlineMode outlineMode, List<IOutline> outlines)
    {
        if (_instance)
            _instance.SetOutlineInternal(outlineMode, outlines);
    }

#if !BITCRAFT_LINEWORK
    internal static bool TryGetFallbackMasks(out uint depthTested, out uint throughGeometry)
    {
        depthTested = _instance ? _instance.outlineLayer : 0;
        throughGeometry = _instance ? _instance.noDepthTestOutlineLayer : 0;
        return _instance && _highlightEnabled && HighlightLookupEntries.Count > 0;
    }
#endif

    private void Awake()
    {
        _instance = this;
        _outlineLayer = (int)Mathf.Log(outlineLayer, 2);
        _noDepthTestOutlineLayer = (int)Mathf.Log(noDepthTestOutlineLayer, 2);
        _currentOutlines = new List<IOutline>();
    }

    private void OnDestroy()
    {
        if (_instance != this)
            return;

        SetHighlight(false);
        _instance = null;
        HighlightLookupEntries.Clear();
    }

    private void SetOutlineInternal(OutlineMode outlineMode, List<IOutline> outlines)
    {
        if (CameraController.Instance.ShowingMap ||
            !CameraManager.InGame)
        {
            SetHighlight(false);
            _currentOutlines.Clear();
            return;
        }

        if (_currentOutlines.SequenceEqual(outlines) && _currentOutlineMode == outlineMode)
        {
            return;
        }

        SetHighlight(false);

        _currentOutlines.Clear();
        if (outlines.Count == 0)
        {
            return;
        }

        _currentOutlines.AddRange(outlines);

        _currentOutlineMode = outlineMode;
        Shader.SetGlobalColor(OutlineColorGlobalPropId, GetOutlineColor(_currentOutlineMode));
        Zilean.StartRoutine(SetHighlightNextFrame());
    }

    private IEnumerator SetHighlightNextFrame()
    {
        yield return null;
        SetHighlight(true);
    }

    private void SetHighlight(bool enabled)
    {
        if (enabled == _highlightEnabled || _currentOutlines.Count == 0)
        {
            return;
        }

        if (enabled)
        {
            HighlightLookupEntries.Clear();

            foreach (var outline in _currentOutlines)
            {
                var renderers = outline?.GetRenderers();
                if (renderers == null)
                {
                    continue;
                }

                foreach (var renderer in renderers)
                {
                    // The cached renderer list outlives the objects in it, so entries can already be
                    // destroyed by the time a highlight is built.
                    if (renderer == null)
                    {
                        continue;
                    }

                    // Don't do outlines for shuriken particle systems.
                    if (renderer is ParticleSystemRenderer)
                    {
                        continue;
                    }

                    HighlightLookupEntries.Add(new HighlightLookupEntry
                    {
                        Renderer = renderer,
                        OutlineLayer = outline.OutlineRendersThroughGeometry ? _noDepthTestOutlineLayer : _outlineLayer,
                        OriginalRenderMask = renderer.renderingLayerMask,
                    });
                }
            }
        }

        foreach (var entry in HighlightLookupEntries)
        {
            if (entry.Renderer == null || entry.Renderer.gameObject == null)
            {
                continue;
            }

            entry.Renderer.renderingLayerMask =
                enabled ? entry.OriginalRenderMask | 1u << entry.OutlineLayer : entry.OriginalRenderMask;
        }

        _highlightEnabled = enabled;
    }

    private Color GetOutlineColor(OutlineMode mode)
    {
        return mode switch
        {
            OutlineMode.Green => greenColor,
            OutlineMode.Orange => orangeColor,
            OutlineMode.Red => redColor,
            OutlineMode.Blue => blueColor,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, null)
        };
    }
}