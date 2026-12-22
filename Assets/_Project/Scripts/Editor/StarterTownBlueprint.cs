using System;
using BitCraft.Spacetime;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

internal static class StarterTownBlueprint
{
    private const string AssetPath = "Assets/_Project/Tools/Blueprints/Flat (Ruined Town).json";
    private const int RuinedTownRecipeId = 1989227677;

    internal static string Load()
    {
#if BITCRAFT_PRODUCTION
        throw new InvalidOperationException("Starter-town placement is disabled by BITCRAFT_PRODUCTION.");
#else
        // This is part of world setup, not a blueprint from the user's editable global shelf.
        var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(AssetPath);
        if (asset == null)
            throw new InvalidOperationException($"Restore the checked-in starter-town blueprint at '{AssetPath}'.");

        var json = asset.text;
        try
        {
            var blueprint = JObject.Parse(json);
            if (!(blueprint["Terrain"] is JArray terrain) || terrain.Count == 0 ||
                !(blueprint["AreaSmallTiles"] is JArray area) || area.Count == 0)
                throw new InvalidOperationException($"The starter-town blueprint at '{AssetPath}' needs terrain and a placement area.");
        }
        catch (JsonException e)
        {
            throw new InvalidOperationException($"The starter-town blueprint at '{AssetPath}' is not valid JSON.", e);
        }

        return json;
#endif
    }

    internal static bool TryPrepare(bool placeStarterTown, out string blueprintJson)
    {
        blueprintJson = null;
        if (!placeStarterTown)
            return true;

        try
        {
            blueprintJson = Load();
            return true;
        }
        catch (InvalidOperationException e)
        {
            Debug.LogError(e.Message);
            EditorUtility.DisplayDialog("Starter town unavailable", e.Message, "OK");
            return false;
        }
    }

    internal static void Place(OffsetCoordinatesSmallMessage center, string blueprintJson, Action<string, object[]> callReducer)
    {
        var settingsJson = JsonConvert.SerializeObject(BlueprintManager.BlueprintSettings.Default);
        callReducer("blueprint_place", new object[] { center, blueprintJson, settingsJson, 0, 0 });
        callReducer("cheat_building_place", new object[] { new PlayerProjectSitePlaceRequest(center, RuinedTownRecipeId, 0, 0) });
    }
}
