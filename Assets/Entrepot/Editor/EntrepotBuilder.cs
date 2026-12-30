// Construit l'entrepot (pieces Quixel "Warehouse") dans la scene Lobby.
// Menu Unity : Entrepot
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace EntrepotFab
{
    public static class EntrepotBuilder
    {
        const string Dossier = "Assets/Entrepot";
        const string Scene = "Assets/Scenes/Lobby.unity";
        const string PrefabJoueur = "Assets/VRMPAssets/Prefabs/PrefabVariants/XR Origin Hands (XR Rig) MP Template Variant.prefab";
        const string NomRacine = "Entrepot_Fab";

        [System.Serializable] class Modele { public string nom, materiau, loin; public float[] taille; }
        [System.Serializable] class Materiau
        {
            public string nom, couleur, normale, masque;
            public int alpha, taille, deuxFaces;
            public float[] teinte, emission;
            public float lissage;
        }
        [System.Serializable] class Objet { public string m, g; public float[] p, r; public float s, lm; public int c; }
        [System.Serializable] class Lampe { public float[] p; }
        [System.Serializable] class Bloc { public string nom; public float[] centre, taille; }
        [System.Serializable] class Verriere { public float[] p, taille; }
        [System.Serializable] class Vue { public float[] p, r; public float champ; }
        [System.Serializable] class Donnees
        {
            public List<Modele> modeles;
            public List<Materiau> materiaux;
            public List<Objet> objets;
            public List<Lampe> lampes;
            public List<Bloc> blocs;
            public List<float> sondes;
            public Vue camera;
            public float[] joueur;
            public List<Verriere> verrieres;
        }

        // ------------------------------------------------------------------ menus

        [MenuItem("Entrepot/1 - Construire dans la scene Lobby")]
        static void Construire()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Entrepot", "Quitte d'abord le mode Play.", "OK");
                return;
            }
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null)
            {
                EditorUtility.DisplayDialog("Entrepot", "Shader URP/Lit introuvable.", "OK");
                return;
            }
            if (!OuvrirLobby()) return;

            AssetDatabase.Refresh();
            Donnees d = JsonUtility.FromJson<Donnees>(File.ReadAllText(Dossier + "/disposition.json"));

            try
            {
                EditorUtility.DisplayProgressBar("Entrepot", "Import des textures et des modeles...", 0.1f);
                ReglerImports(d);

                EditorUtility.DisplayProgressBar("Entrepot", "Creation des materiaux...", 0.6f);
                Dictionary<string, Material> mats = CreerMateriaux(d, lit);

                EditorUtility.DisplayProgressBar("Entrepot", "Creation des prefabs...", 0.7f);
                Dictionary<string, GameObject> prefabs = CreerPrefabs(d, mats);

                EditorUtility.DisplayProgressBar("Entrepot", "Montage de la scene...", 0.85f);
                SupprimerRacine();
                Monter(d, prefabs);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Entrepot] Termine : " + d.objets.Count + " objets. Verifie le resultat, puis Ctrl+S pour enregistrer.");
        }

        [MenuItem("Entrepot/2 - Calculer l'eclairage (enregistre la scene)")]
        static void Eclairage()
        {
            if (EditorApplication.isPlaying || !OuvrirLobby()) return;
            if (TrouverRacine() == null)
            {
                EditorUtility.DisplayDialog("Entrepot", "Lance d'abord l'etape 1.", "OK");
                return;
            }

            string chemin = Dossier + "/EclairageEntrepot.lighting";
            LightingSettings ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(chemin);
            if (ls == null)
            {
                ls = new LightingSettings();
                AssetDatabase.CreateAsset(ls, chemin);
            }
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            ls.lightmapResolution = 24f;
            ls.lightmapMaxSize = 2048;
            ls.lightmapPadding = 2;
            ls.directSampleCount = 32;
            ls.indirectSampleCount = 256;
            ls.maxBounces = 3;
            ls.ao = true;
            ls.aoMaxDistance = 0.6f;
            EditorUtility.SetDirty(ls);
            AssetDatabase.SaveAssets();
            Lightmapping.lightingSettings = ls;

            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            if (Lightmapping.BakeAsync())
                Debug.Log("[Entrepot] Calcul de l'eclairage lance (progression en bas a droite de Unity).");
            else
                Debug.LogError("[Entrepot] Le calcul de l'eclairage n'a pas pu demarrer.");
        }

        [MenuItem("Entrepot/3 - Placer le joueur VR")]
        static void PlacerJoueur()
        {
            if (EditorApplication.isPlaying || !OuvrirLobby()) return;
            AjouterJoueur(JsonUtility.FromJson<Donnees>(File.ReadAllText(Dossier + "/disposition.json")));
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Entrepot] Joueur VR place dans l'allee centrale.");
        }

        [MenuItem("Entrepot/Retirer l'entrepot de la scene")]
        static void Retirer()
        {
            if (EditorApplication.isPlaying || !OuvrirLobby()) return;
            SupprimerRacine();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }

        // ------------------------------------------------------------------ scene

        static bool OuvrirLobby()
        {
            if (SceneManager.GetActiveScene().path == Scene) return true;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return false;
            EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);
            return true;
        }

        static GameObject TrouverRacine()
        {
            return SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == NomRacine);
        }

        static void SupprimerRacine()
        {
            GameObject r = TrouverRacine();
            if (r != null) Object.DestroyImmediate(r);
        }

        // ------------------------------------------------------------------ imports

        static void ReglerImports(Donnees d)
        {
            var aReimporter = new List<string>();

            foreach (Materiau m in d.materiaux)
            {
                bool alpha = m.alpha == 1;
                ReglerTexture(m.couleur, m.taille, false, true, alpha, aReimporter);
                ReglerTexture(m.normale, m.taille, true, false, false, aReimporter);
                ReglerTexture(m.masque, 1024, false, false, false, aReimporter);
            }

            var decals = new HashSet<string>(d.materiaux.Where(m => m.alpha == 1).Select(m => m.nom));
            foreach (Modele mo in d.modeles)
            {
                string chemin = CheminModele(mo.nom);
                ModelImporter mi = AssetImporter.GetAtPath(chemin) as ModelImporter;
                if (mi == null)
                {
                    Debug.LogError("[Entrepot] Modele introuvable : " + chemin);
                    continue;
                }
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.animationType = ModelImporterAnimationType.None;
                mi.importAnimation = false;
                mi.importNormals = ModelImporterNormals.Calculate;
                mi.normalSmoothingAngle = 50f;
                mi.importTangents = ModelImporterTangents.CalculateMikk;
                mi.generateSecondaryUV = !decals.Contains(mo.materiau);
                mi.isReadable = false;
                if (!aReimporter.Contains(chemin)) aReimporter.Add(chemin);
            }

            try
            {
                AssetDatabase.StartAssetEditing();
                foreach (string c in aReimporter)
                {
                    AssetImporter imp = AssetImporter.GetAtPath(c);
                    if (imp != null) imp.SaveAndReimport();
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }
        }

        static void ReglerTexture(string chemin, int taille, bool normale, bool srgb, bool alpha, List<string> liste)
        {
            if (string.IsNullOrEmpty(chemin) || liste.Contains(chemin)) return;
            TextureImporter ti = AssetImporter.GetAtPath(chemin) as TextureImporter;
            if (ti == null)
            {
                Debug.LogError("[Entrepot] Texture introuvable : " + chemin);
                return;
            }
            ti.textureType = normale ? TextureImporterType.NormalMap : TextureImporterType.Default;
            if (!normale) ti.sRGBTexture = srgb;
            ti.alphaIsTransparency = alpha;
            ti.wrapMode = alpha ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.maxTextureSize = taille;

            // Quest : compression ASTC
            TextureImporterPlatformSettings android = ti.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.maxTextureSize = taille;
            android.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(android);
            liste.Add(chemin);
        }

        // ------------------------------------------------------------------ materiaux

        static Dictionary<string, Material> CreerMateriaux(Donnees d, Shader lit)
        {
            Dossiers("Materiaux");
            var res = new Dictionary<string, Material>();
            foreach (Materiau m in d.materiaux)
            {
                string chemin = Dossier + "/Materiaux/" + m.nom + ".mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(chemin);
                if (mat == null)
                {
                    mat = new Material(lit);
                    AssetDatabase.CreateAsset(mat, chemin);
                }
                mat.shader = lit;
                mat.SetTexture("_BaseMap", Tex(m.couleur));
                mat.SetColor("_BaseColor", new Color(m.teinte[0], m.teinte[1], m.teinte[2], 1f).gamma);
                mat.SetFloat("_Smoothness", m.lissage);
                mat.SetFloat("_Metallic", 0f);

                Texture2D normale = Tex(m.normale);
                mat.SetTexture("_BumpMap", normale);
                Cle(mat, "_NORMALMAP", normale != null);

                Texture2D masque = Tex(m.masque);
                mat.SetTexture("_MetallicGlossMap", masque);
                mat.SetTexture("_OcclusionMap", masque);
                Cle(mat, "_METALLICSPECGLOSSMAP", masque != null);
                Cle(mat, "_OCCLUSIONMAP", masque != null);

                mat.SetFloat("_Cull", m.deuxFaces == 1 ? (float)CullMode.Off : (float)CullMode.Back);
                mat.doubleSidedGI = m.deuxFaces == 1;

                if (m.alpha == 1)
                {
                    mat.SetFloat("_Surface", 1f);
                    mat.SetFloat("_Blend", 0f);
                    mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                    mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                    mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                    mat.SetFloat("_ZWrite", 0f);
                    mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.renderQueue = (int)RenderQueue.Transparent;
                }
                if (m.emission != null && m.emission.Length == 3)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", new Color(m.emission[0], m.emission[1], m.emission[2], 1f));
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                }
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
                res[m.nom] = mat;
            }
            AssetDatabase.SaveAssets();
            return res;
        }

        static void Cle(Material m, string cle, bool actif)
        {
            if (actif) m.EnableKeyword(cle);
            else m.DisableKeyword(cle);
        }

        static Texture2D Tex(string chemin)
        {
            return string.IsNullOrEmpty(chemin) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(chemin);
        }

        // ------------------------------------------------------------------ prefabs

        static Dictionary<string, GameObject> CreerPrefabs(Donnees d, Dictionary<string, Material> mats)
        {
            Dossiers("Prefabs");
            var res = new Dictionary<string, GameObject>();
            var decals = new HashSet<string>(d.materiaux.Where(m => m.alpha == 1).Select(m => m.nom));

            foreach (Modele mo in d.modeles)
            {
                Mesh mesh = AssetDatabase.LoadAllAssetsAtPath(CheminModele(mo.nom)).OfType<Mesh>().FirstOrDefault();
                if (mesh == null)
                {
                    Debug.LogError("[Entrepot] Pas de maillage dans " + mo.nom);
                    continue;
                }
                float attendu = Mathf.Max(mo.taille[0], mo.taille[1], mo.taille[2]);
                Vector3 t = mesh.bounds.size;
                float obtenu = Mathf.Max(t.x, t.y, t.z);
                if (Mathf.Abs(obtenu / attendu - 1f) > 0.02f)
                    Debug.LogWarning("[Entrepot] Taille inattendue pour " + mo.nom + " : " + obtenu + " m au lieu de " + attendu + " m");

                var go = new GameObject(mo.nom);
                bool decal = decals.Contains(mo.materiau);
                Modele loin = string.IsNullOrEmpty(mo.loin) ? null : d.modeles.First(x => x.nom == mo.loin);
                if (loin == null)
                {
                    Affichage(go, mesh, mats[mo.materiau], decal);
                }
                else
                {
                    Mesh meshLoin = AssetDatabase.LoadAllAssetsAtPath(CheminModele(loin.nom)).OfType<Mesh>().First();
                    var pres = new GameObject("Detail");
                    pres.transform.SetParent(go.transform, false);
                    var distant = new GameObject("Loin");
                    distant.transform.SetParent(go.transform, false);
                    Renderer r0 = Affichage(pres, mesh, mats[mo.materiau], decal);
                    Renderer r1 = Affichage(distant, meshLoin, mats[loin.materiau], decal);
                    LODGroup lod = go.AddComponent<LODGroup>();
                    lod.SetLODs(new[]
                    {
                        new LOD(Mathf.Clamp(obtenu * 0.13f, 0.05f, 0.6f), new[] { r0 }),
                        new LOD(0.002f, new[] { r1 })
                    });
                    lod.RecalculateBounds();
                }
                if (!decal)
                {
                    BoxCollider bc = go.AddComponent<BoxCollider>();
                    bc.center = mesh.bounds.center;
                    bc.size = mesh.bounds.size;
                }
                res[mo.nom] = PrefabUtility.SaveAsPrefabAsset(go, Dossier + "/Prefabs/" + mo.nom + ".prefab");
                Object.DestroyImmediate(go);
            }
            return res;
        }

        static Renderer Affichage(GameObject go, Mesh mesh, Material mat, bool decal)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            if (decal) mr.shadowCastingMode = ShadowCastingMode.Off;
            return mr;
        }

        // ------------------------------------------------------------------ montage

        static void Monter(Donnees d, Dictionary<string, GameObject> prefabs)
        {
            Transform racine = new GameObject(NomRacine).transform;
            var groupes = new Dictionary<string, Transform>();

            foreach (Objet o in d.objets)
            {
                GameObject prefab;
                if (!prefabs.TryGetValue(o.m, out prefab)) continue;

                Transform parent;
                if (!groupes.TryGetValue(o.g, out parent))
                {
                    parent = new GameObject(o.g).transform;
                    parent.SetParent(racine, false);
                    groupes[o.g] = parent;
                }

                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
                go.transform.localPosition = V(o.p);
                go.transform.localRotation = Quaternion.Euler(o.r[0], o.r[1], o.r[2]);
                go.transform.localScale = Vector3.one * o.s;

                BoxCollider bc = go.GetComponent<BoxCollider>();
                if (bc != null && o.c == 0) bc.enabled = false;

                StaticEditorFlags f = StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccludeeStatic;
                // les verrieres laissent passer la lumiere : elles ne participent pas au calcul
                bool eclaire = o.g != "Marquage" && o.g != "Verrieres";
                if (eclaire)
                    f |= StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.ReflectionProbeStatic;

                foreach (MeshRenderer mr in go.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!eclaire) mr.shadowCastingMode = ShadowCastingMode.Off;
                    else
                    {
                        // pieces fines (racks, palettes) : sondes de lumiere plutot que lightmap
                        mr.receiveGI = o.lm <= 0.3f ? ReceiveGI.LightProbes : ReceiveGI.Lightmaps;
                        mr.scaleInLightmap = o.lm;
                    }
                    GameObjectUtility.SetStaticEditorFlags(mr.gameObject, f);
                }
            }

            Collisions(d, racine);
            Lumieres(d, racine);
            Ambiance(d);
            AjouterJoueur(d);
            AjouterGestionnaires();
        }

        // Gestionnaires multijoueur, avec les memes reglages que dans "scene complete".
        // Cette scene est seulement lue, jamais modifiee.
        static void AjouterGestionnaires()
        {
            string[] prefabs =
            {
                "Assets/VRMPAssets/Prefabs/Managers/Network Manager VR Multiplayer.prefab",
                "Assets/VRMPAssets/Prefabs/Managers/XRI Network Game Manager.prefab"
            };
            const string modele = "Assets/Scenes/scene complete.unity";

            var lobby = SceneManager.GetActiveScene();
            string[] manquants = prefabs.Where(p => Instance(lobby.GetRootGameObjects(), p) == null).ToArray();
            if (manquants.Length == 0) return;

            var source = EditorSceneManager.OpenScene(modele, OpenSceneMode.Additive);
            try
            {
                foreach (string chemin in manquants)
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(chemin);
                    if (prefab == null)
                    {
                        Debug.LogError("[Entrepot] Gestionnaire introuvable : " + chemin);
                        continue;
                    }
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, lobby);
                    GameObject original = Instance(source.GetRootGameObjects(), chemin);
                    if (original == null) continue;

                    // on laisse de cote les references vers des objets de l'autre scene et les champs qui n'existent plus
                    PropertyModification[] mods = PrefabUtility.GetPropertyModifications(original)
                        .Where(m => m.target != null)
                        .Where(m => m.objectReference == null || EditorUtility.IsPersistent(m.objectReference))
                        .Where(m => new SerializedObject(m.target).FindProperty(m.propertyPath) != null || m.propertyPath.Contains("Array."))
                        .ToArray();
                    PrefabUtility.SetPropertyModifications(go, mods);
                }
            }
            finally
            {
                EditorSceneManager.CloseScene(source, true);
                SceneManager.SetActiveScene(lobby);
            }
        }

        static GameObject Instance(GameObject[] racines, string cheminPrefab)
        {
            return racines.FirstOrDefault(g => PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(g) == cheminPrefab);
        }

        // Le template teleporte le joueur au demarrage (CharacterResetter) : on vise l'allee centrale.
        // Modifie seulement l'instance de cette scene, pas le prefab.
        static void ReglerDepart(GameObject joueur, Vector3 depart)
        {
            joueur.transform.SetPositionAndRotation(depart, Quaternion.identity);
            foreach (MonoBehaviour mb in joueur.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().Name != "CharacterResetter") continue;
                var so = new SerializedObject(mb);
                foreach (string nom in new[] { "offlinePosition", "onlinePosition" })
                {
                    SerializedProperty p = so.FindProperty(nom);
                    if (p != null) p.vector3Value = depart + Vector3.up * 0.05f;
                }
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        // Joueur VR : meme prefab que dans les autres scenes du projet
        static void AjouterJoueur(Donnees d)
        {
            var existant = Object.FindFirstObjectByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include);
            if (existant != null)
            {
                ReglerDepart(existant.gameObject, V(d.joueur));
                return;
            }

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabJoueur);
            if (prefab == null)
            {
                Debug.LogError("[Entrepot] Prefab du XR Origin introuvable : " + PrefabJoueur);
                return;
            }
            var joueur = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            joueur.transform.SetPositionAndRotation(V(d.joueur), Quaternion.identity);

            foreach (Camera c in joueur.GetComponentsInChildren<Camera>(true))
            {
                if (!c.CompareTag("MainCamera")) continue;
                c.clearFlags = CameraClearFlags.SolidColor;
                c.backgroundColor = new Color(0.035f, 0.035f, 0.05f);
            }

            ReglerDepart(joueur, V(d.joueur));

            // une seule camera principale active
            GameObject ancienne = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "Main Camera");
            if (ancienne != null) ancienne.SetActive(false);
        }

        // Fond sombre et point de vue de l'image de reference
        static void Ambiance(Donnees d)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.40f, 0.43f, 0.48f);
            RenderSettings.ambientEquatorColor = new Color(0.27f, 0.28f, 0.31f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.13f, 0.12f);

            // camera d'ensemble : objet "Main Camera" a la racine (peut etre desactive)
            GameObject goCam = SceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == "Main Camera");
            Camera cam = goCam != null ? goCam.GetComponent<Camera>() : null;
            if (cam == null) return;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.035f, 0.035f, 0.05f);
            cam.transform.position = V(d.camera.p);
            cam.transform.rotation = Quaternion.Euler(d.camera.r[0], d.camera.r[1], d.camera.r[2]);
            cam.fieldOfView = d.camera.champ;
            EditorUtility.SetDirty(cam);

            SceneView sv = SceneView.lastActiveSceneView;
            if (sv != null)
            {
                sv.AlignViewToObject(cam.transform);
                sv.Repaint();
            }
        }

        static void Collisions(Donnees d, Transform racine)
        {
            Transform c = new GameObject("Collisions").transform;
            c.SetParent(racine, false);
            foreach (Bloc b in d.blocs)
            {
                var go = new GameObject(b.nom);
                go.transform.SetParent(c, false);
                go.transform.localPosition = V(b.centre);
                go.AddComponent<BoxCollider>().size = V(b.taille);
            }
        }

        static void Lumieres(Donnees d, Transform racine)
        {
            Transform g = new GameObject("Lumieres").transform;
            g.SetParent(racine, false);

            // Soleil : la lumiere directionnelle deja presente dans la scene, sinon une nouvelle
            Light soleil = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
            if (soleil == null)
            {
                var s = new GameObject("Soleil");
                s.transform.SetParent(g, false);
                s.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
                soleil = s.AddComponent<Light>();
                soleil.type = LightType.Directional;
            }
            soleil.transform.rotation = Quaternion.Euler(48f, 40f, 0f);
            soleil.color = new Color(1f, 0.95f, 0.87f);
            soleil.intensity = 2.4f;
            soleil.shadows = LightShadows.Soft;
            soleil.lightmapBakeType = LightmapBakeType.Baked;
            EditorUtility.SetDirty(soleil);

            for (int i = 0; i < d.lampes.Count; i++)
            {
                var go = new GameObject("Lampe_" + (i + 1));
                go.transform.SetParent(g, false);
                go.transform.localPosition = V(d.lampes[i].p);
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Light l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(1f, 0.85f, 0.66f);
                l.intensity = 7f;
                l.range = 9f;
                l.spotAngle = 140f;
                l.innerSpotAngle = 70f;
                l.shadows = LightShadows.Soft;
                l.lightmapBakeType = LightmapBakeType.Baked;
            }

            // Lumiere du ciel par les verrieres (precalculee)
            for (int i = 0; i < d.verrieres.Count; i++)
            {
                var go = new GameObject("Ciel_verriere_" + (i + 1));
                go.transform.SetParent(g, false);
                go.transform.localPosition = V(d.verrieres[i].p);
                go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                Light l = go.AddComponent<Light>();
                l.type = LightType.Rectangle;
                l.areaSize = new Vector2(d.verrieres[i].taille[0], d.verrieres[i].taille[1]);
                l.color = new Color(0.80f, 0.90f, 1f);
                l.intensity = 3f;
                l.range = 14f;
                l.shadows = LightShadows.Soft;
                l.lightmapBakeType = LightmapBakeType.Baked;
            }

            // Sondes pour les objets mobiles (mains, avatars) et les racks
            var sondes = new List<Vector3>();
            for (int i = 0; i + 2 < d.sondes.Count; i += 3)
                sondes.Add(new Vector3(d.sondes[i], d.sondes[i + 1], d.sondes[i + 2]));
            var gs = new GameObject("Sondes_lumiere");
            gs.transform.SetParent(g, false);
            gs.AddComponent<LightProbeGroup>().probePositions = sondes.ToArray();

            var gr = new GameObject("Sonde_reflexion");
            gr.transform.SetParent(g, false);
            gr.transform.localPosition = new Vector3(-0.8f, 2f, -1f);
            ReflectionProbe rp = gr.AddComponent<ReflectionProbe>();
            rp.mode = ReflectionProbeMode.Baked;
            rp.resolution = 128;
            rp.center = new Vector3(0.8f, 1f, 1f);
            rp.size = new Vector3(16f, 6.5f, 18f);
        }

        // ------------------------------------------------------------------ outils

        static Vector3 V(float[] a) { return new Vector3(a[0], a[1], a[2]); }

        static string CheminModele(string nom) { return Dossier + "/Modeles/" + nom + ".obj"; }

        static void Dossiers(string sous)
        {
            if (!AssetDatabase.IsValidFolder(Dossier + "/" + sous)) AssetDatabase.CreateFolder(Dossier, sous);
        }
    }
}
