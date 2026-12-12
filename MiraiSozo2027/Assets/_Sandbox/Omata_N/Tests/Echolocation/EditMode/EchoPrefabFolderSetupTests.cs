using System.Linq;
using Aura.Echolocation;
using Aura.Echolocation.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class EchoPrefabFolderSetupTests
{
    private const string Folder = "Assets/_EchoPrefabFolderSetupTests";
    private const string SubFolder = Folder + "/Sub";
    private const string BasePath = Folder + "/PF_Base.prefab";
    private const string VariantPath = SubFolder + "/PF_BaseVariant.prefab";
    private const string TaggedPath = SubFolder + "/PF_Tagged.prefab";
    private const string PlainPath = SubFolder + "/PF_Plain.prefab";
    private EchoTagDefinition _tagA;
    private EchoTagDefinition _tagB;

    [SetUp]
    public void SetUp()
    {
        AssetDatabase.DeleteAsset(Folder);
        AssetDatabase.CreateFolder("Assets", "_EchoPrefabFolderSetupTests");
        AssetDatabase.CreateFolder(Folder, "Sub");
        _tagA = CreateTag("SO_ET_TestA");
        _tagB = CreateTag("SO_ET_TestB");

        SavePrefab(new GameObject("PF_Base"), BasePath);
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(BasePath));
        PrefabUtility.SaveAsPrefabAsset(instance, VariantPath);
        Object.DestroyImmediate(instance);

        var tagged = new GameObject("PF_Tagged");
        tagged.AddComponent<EchoTarget>().Definition = _tagA;
        SavePrefab(tagged, TaggedPath);
    }

    [TearDown]
    public void TearDown() => AssetDatabase.DeleteAsset(Folder);

    [Test]
    public void BasePrefabComesBeforeItsVariant()
    {
        var prefabs = EchoPrefabFolderSetup.FindPrefabs(Folder);
        Assert.That(prefabs.IndexOf(BasePath), Is.LessThan(prefabs.IndexOf(VariantPath)));
        Assert.That(prefabs, Does.Contain(TaggedPath));
    }

    [Test]
    public void AddsEchoTargetOnlyWhereMissingAndVariantInheritsIt()
    {
        var prefabs = EchoPrefabFolderSetup.FindPrefabs(Folder);
        var candidates = EchoPrefabFolderSetup.FindTargetlessPrefabs(prefabs);
        Assert.That(candidates, Is.EqualTo(new[] { BasePath }));

        Assert.That(EchoPrefabFolderSetup.AddEchoTargets(candidates, false), Is.EqualTo(1));
        var baseTarget = Load(BasePath).GetComponent<EchoTarget>();
        Assert.That(baseTarget, Is.Not.Null);
        Assert.That(baseTarget.enabled, Is.False);
        var variantTarget = Load(VariantPath).GetComponent<EchoTarget>();
        Assert.That(variantTarget, Is.Not.Null);
        Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(variantTarget), Is.EqualTo(baseTarget));
    }

    [Test]
    public void AssignsTagWithoutReplacingExistingTagsByDefault()
    {
        EchoPrefabFolderSetup.AddEchoTargets(new[] { BasePath }, true);
        SavePrefab(new GameObject("PF_Plain"), PlainPath);
        var prefabs = EchoPrefabFolderSetup.FindPrefabs(Folder);

        var candidates = EchoPrefabFolderSetup.FindTagCandidates(prefabs, _tagB, false);
        Assert.That(candidates, Is.EqualTo(new[] { BasePath }));
        Assert.That(EchoPrefabFolderSetup.AssignTag(candidates, _tagB, false), Is.EqualTo(1));

        Assert.That(Load(BasePath).GetComponent<EchoTarget>().OwnDefinition, Is.EqualTo(_tagB));
        Assert.That(Load(VariantPath).GetComponent<EchoTarget>().OwnDefinition, Is.EqualTo(_tagB));
        Assert.That(Load(TaggedPath).GetComponent<EchoTarget>().OwnDefinition, Is.EqualTo(_tagA));
        Assert.That(Load(PlainPath).GetComponent<EchoTarget>(), Is.Null);
        // 派生プレハブは元の値を受け継いでいるだけで、自分で上書きしていない。
        var modifications = PrefabUtility.GetPropertyModifications(Load(VariantPath)) ?? new PropertyModification[0];
        Assert.That(modifications.Any(modification => modification.propertyPath == "_definition"), Is.False);
    }

    [Test]
    public void ReplacesExistingTagsWhenAllowed()
    {
        var prefabs = EchoPrefabFolderSetup.FindPrefabs(Folder);
        var candidates = EchoPrefabFolderSetup.FindTagCandidates(prefabs, _tagB, true);
        Assert.That(candidates, Is.EqualTo(new[] { TaggedPath }));
        EchoPrefabFolderSetup.AssignTag(candidates, _tagB, true);
        Assert.That(Load(TaggedPath).GetComponent<EchoTarget>().OwnDefinition, Is.EqualTo(_tagB));
    }

    private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    private static void SavePrefab(GameObject root, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    private static EchoTagDefinition CreateTag(string name)
    {
        var tag = ScriptableObject.CreateInstance<EchoTagDefinition>();
        AssetDatabase.CreateAsset(tag, $"{Folder}/{name}.asset");
        return tag;
    }
}
