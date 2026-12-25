using System.IO;

namespace Baps;

public static class CatalogService
{
    public static void Load()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "data");
        var catalogPath = Path.Combine(dir, "vehicle_catalog.json");
        var materialsPath = Path.Combine(dir, "vehicle_materials.json");
        if (File.Exists(catalogPath))
        {
            try { AppState.Catalog = JsonUtil.Read<VehicleCatalog>(catalogPath); }
            catch { AppState.Catalog = new VehicleCatalog(); }
        }
        if (File.Exists(materialsPath))
        {
            try { AppState.Materials = JsonUtil.Read<MaterialMappingData>(materialsPath); }
            catch { AppState.Materials = new MaterialMappingData(); }
        }
        if (AppState.Materials.Vehicles == null) AppState.Materials.Vehicles = new();
    }

    public static List<MaterialRule> GetRules(string vehicleId, string variantId)
    {
        if (AppState.Materials == null || AppState.Materials.Vehicles == null) return null;
        if (!AppState.Materials.Vehicles.TryGetValue(vehicleId, out var variants) || variants == null) return null;
        if (variants.TryGetValue(variantId, out var rules)) return rules;
        if (variants.TryGetValue("base", out rules)) return rules;
        foreach (var kv in variants) return kv.Value;
        return null;
    }

    public static CatalogVehicle FindVehicle(string id)
    {
        return AppState.Catalog.Vehicles.FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));
    }
}
