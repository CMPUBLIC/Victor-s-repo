using UnityEditor;

namespace EcoWash.EditorTools
{
    /// <summary>
    /// Import rules for the Blender-generated FBX files:
    ///  * machines stay CPU-readable (GrimeSurface rasterises their UVs at runtime)
    ///  * normals are recalculated with a hard-edge angle so bevels read crisply
    ///  * no imported materials/animations - shaders are assigned in code
    /// </summary>
    public class ModelImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/EcoWash/Models/")) return;
            var mi = (ModelImporter)assetImporter;
            bool machine = assetPath.Contains("/Machines/");
            mi.isReadable = machine;
            mi.importNormals = ModelImporterNormals.Calculate;
            mi.normalSmoothingAngle = 40f;
            mi.importTangents = ModelImporterTangents.None;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importBlendShapes = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.indexFormat = ModelImporterIndexFormat.Auto;
            mi.generateSecondaryUV = false;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
        }
    }
}
