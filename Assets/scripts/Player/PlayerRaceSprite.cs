using System;
using UnityEngine;

#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

[DisallowMultipleComponent]
public class PlayerRaceSprite : MonoBehaviour
{
    [Serializable]
    private class RaceAnimationSet
    {
        public RaceData race;
        public AnimatorOverrideController controller;
    }

    [SerializeField] private CharacterDatabase database;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Sprite defaultSprite;
    [SerializeField] private Animator animator;

    [SerializeField, HideInInspector]
    private RuntimeAnimatorController baseController;

    [Header("Generated for Builds")]
    [SerializeField] private RaceAnimationSet[] raceAnimations = Array.Empty<RaceAnimationSet>();

    private RuntimeAnimatorController originalController;

#if UNITY_EDITOR
    private readonly Dictionary<RaceData, AnimatorOverrideController> playModeOverrides =
        new Dictionary<RaceData, AnimatorOverrideController>();
    private readonly List<UnityEngine.Object> playModeAssets = new List<UnityEngine.Object>();
#endif

    public void ApplyCharacter(CharacterData character)
    {
        if (character != null)
            ApplyRace(character.raceId);
    }

    public void ApplyRace(string raceId)
    {
        if (animator == null)
            animator = GetComponent<Animator>();

        if (database == null || animator == null || spriteRenderer == null)
        {
            Debug.LogError(
                "Assign Database, Animator and the body Sprite Renderer to PlayerRaceSprite.",
                this);
            return;
        }

        if (originalController == null)
            originalController = baseController != null ? baseController : animator.runtimeAnimatorController;

        RaceData race = string.IsNullOrEmpty(raceId) ? null : database.GetRace(raceId);
        RaceAnimationSet animationSet = Array.Find(raceAnimations,
            entry => entry != null && entry.race != null && entry.race.raceId == raceId);

        AnimatorOverrideController raceController = animationSet != null
            ? animationSet.controller
            : null;

#if UNITY_EDITOR
        if (raceController == null && race != null && Application.isPlaying)
            raceController = GetPlayModeOverride(race);
#endif

        RuntimeAnimatorController controller = raceController != null ? raceController : originalController;

        if (controller != null && animator.runtimeAnimatorController != controller)
            animator.runtimeAnimatorController = controller;

        if (spriteRenderer.sprite == null)
        {
            Sprite fallback = race != null && race.bodySprite != null ? race.bodySprite : defaultSprite;
            if (fallback != null)
                spriteRenderer.sprite = fallback;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        string raceName = race != null ? race.raceName : "(not in database)";
        string controllerName = controller != null ? controller.name : "(none)";
        string result = raceController != null ? "race override" : "base controller";
        Debug.Log($"[RaceSprite] RaceId='{raceId}', race='{raceName}', controller='{controllerName}' ({result}).", this);
#endif
    }

#if UNITY_EDITOR
    private AnimatorOverrideController GetPlayModeOverride(RaceData race)
    {
        if (playModeOverrides.TryGetValue(race, out AnimatorOverrideController cached))
            return cached;

        if (originalController == null || !spriteRenderer.transform.IsChildOf(animator.transform))
        {
            Debug.LogWarning(
                "[RaceSprite] Cannot build a Play Mode override. Check the original controller and the body renderer.",
                this);
            playModeOverrides[race] = null;
            return null;
        }

        string rendererPath = AnimationUtility.CalculateTransformPath(spriteRenderer.transform, animator.transform);
        AnimatorOverrideController controller = PrepareRaceOverride(
            race, originalController, rendererPath, out var overrides, out var clips, out int matches);

        if (controller != null)
        {
            controller.name = $"{race.raceId} (Play Mode)";
            controller.ApplyOverrides(overrides);
            playModeAssets.Add(controller);
            foreach (AnimationClip clip in clips)
                playModeAssets.Add(clip);

            Debug.Log($"[RaceSprite] Play Mode override for '{race.raceName}': {clips.Count} clips, {matches} matching keys.", this);
        }
        else if (matches == 0)
        {
            string targetPath = string.IsNullOrEmpty(rendererPath) ? "(Animator object)" : rendererPath;
            Debug.LogWarning(
                $"[RaceSprite] No matching keys for '{race.raceName}' on '{targetPath}'. " +
                "Check Body Sprite, Body Frames and the Sprite track on that object.",
                this);
        }

        playModeOverrides[race] = controller;
        return controller;
    }

    private void OnDestroy()
    {
        foreach (UnityEngine.Object asset in playModeAssets)
            Destroy(asset);
    }

    [ContextMenu("Generate Race Animations")]
    private void GenerateRaceAnimations()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Generate race animations outside Play Mode.", this);
            return;
        }

        Animator targetAnimator = animator != null ? animator : GetComponent<Animator>();
        if (database == null || database.races == null || targetAnimator == null || spriteRenderer == null)
        {
            Debug.LogError(
                "Assign Database, Animator and the body Sprite Renderer before generating race animations.",
                this);
            return;
        }

        if (!spriteRenderer.transform.IsChildOf(targetAnimator.transform))
        {
            Debug.LogError("The body Sprite Renderer must be on the Animator object or one of its children.", this);
            return;
        }

        RuntimeAnimatorController source = targetAnimator.runtimeAnimatorController;
        if (source == null)
        {
            Debug.LogError("Assign the original Animator Controller before generating race animations.", this);
            return;
        }

        string rendererPath = AnimationUtility.CalculateTransformPath(
            spriteRenderer.transform,
            targetAnimator.transform);
        var generated = new List<RaceAnimationSet>();
        string outputFolder = null;
        int matchedKeyCount = 0;

        foreach (RaceData race in database.races)
        {
            if (race == null)
                continue;

            AnimatorOverrideController controller = PrepareRaceOverride(
                race, source, rendererPath, out var overrides, out var changedClips, out int raceMatches);

            matchedKeyCount += raceMatches;
            if (controller == null)
            {
                if (raceMatches == 0)
                {
                    Debug.LogWarning(
                        $"No matching numbered sprite keyframes for '{race.raceName}' on '{spriteRenderer.name}'. " +
                        "Check Body Frames, the renderer and the sprite names in the animation clips.",
                        race);
                }
                continue;
            }

            if (outputFolder == null)
            {
                string uniqueFolder = AssetDatabase.GenerateUniqueAssetPath("Assets/PlayerRaceAnimations");
                string folderGuid = AssetDatabase.CreateFolder("Assets", uniqueFolder.Substring("Assets/".Length));
                outputFolder = AssetDatabase.GUIDToAssetPath(folderGuid);
            }

            string raceName = MakeAssetName(race.raceId, "Race");
            foreach (AnimationClip clip in changedClips)
            {
                string clipName = MakeAssetName(clip.name, "Clip");
                string clipPath = AssetDatabase.GenerateUniqueAssetPath($"{outputFolder}/{raceName}_{clipName}.anim");
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            controller.name = raceName;
            string controllerPath = AssetDatabase.GenerateUniqueAssetPath($"{outputFolder}/{raceName}.overrideController");
            AssetDatabase.CreateAsset(controller, controllerPath);
            controller.ApplyOverrides(overrides);
            EditorUtility.SetDirty(controller);
            generated.Add(new RaceAnimationSet { race = race, controller = controller });
            Debug.Log($"[RaceSprite] Generated '{race.raceName}': {changedClips.Count} clips, {raceMatches} matching keys.", race);
        }

        if (matchedKeyCount == 0)
        {
            Debug.LogError(
                $"No body sprite keyframes matched Body Frames for '{spriteRenderer.name}'. " +
                "Check the selected renderer and the numbers at the end of the sprite names.",
                this);
            return;
        }

        Undo.RecordObject(this, "Generate Race Animations");
        animator = targetAnimator;
        baseController = source;
        raceAnimations = generated.ToArray();
        EditorUtility.SetDirty(this);

        if (PrefabUtility.IsPartOfPrefabInstance(this))
            PrefabUtility.RecordPrefabInstancePropertyModifications(this);

        if (gameObject.scene.IsValid())
            EditorSceneManager.MarkSceneDirty(gameObject.scene);

        AssetDatabase.SaveAssets();
        Debug.Log($"[RaceSprite] Matched {matchedKeyCount} sprite keyframes and generated {generated.Count} race overrides.", this);
    }

    private static AnimatorOverrideController PrepareRaceOverride(
        RaceData race,
        RuntimeAnimatorController source,
        string rendererPath,
        out List<KeyValuePair<AnimationClip, AnimationClip>> overrides,
        out List<AnimationClip> changedClips,
        out int matches)
    {
        overrides = new List<KeyValuePair<AnimationClip, AnimationClip>>();
        changedClips = new List<AnimationClip>();
        matches = 0;

        Dictionary<int, Sprite> framesByNumber = GetRaceFrames(race);
        var existingOverrides = source as AnimatorOverrideController;
        RuntimeAnimatorController sourceBase = existingOverrides != null
            ? existingOverrides.runtimeAnimatorController
            : source;

        if (sourceBase == null || framesByNumber.Count == 0)
            return null;

        var controller = new AnimatorOverrideController(sourceBase);
        (existingOverrides != null ? existingOverrides : controller).GetOverrides(overrides);

        for (int i = 0; i < overrides.Count; i++)
        {
            var entry = overrides[i];
            AnimationClip original = entry.Value != null ? entry.Value : entry.Key;
            AnimationClip raceClip = BuildRaceClip(original, rendererPath, framesByNumber, ref matches);
            if (raceClip == null)
                continue;

            changedClips.Add(raceClip);
            overrides[i] = new KeyValuePair<AnimationClip, AnimationClip>(entry.Key, raceClip);
        }

        if (changedClips.Count > 0)
            return controller;

        if (Application.isPlaying)
            Destroy(controller);
        else
            DestroyImmediate(controller);

        return null;
    }

    private static Dictionary<int, Sprite> GetRaceFrames(RaceData race)
    {
        var framesByNumber = new Dictionary<int, Sprite>();

        if (race.bodySprite != null)
        {
            string path = AssetDatabase.GetAssetPath(race.bodySprite);
            if (!string.IsNullOrEmpty(path))
            {
                foreach (UnityEngine.Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is Sprite frame && TryGetFrameNumber(frame, out int number))
                        framesByNumber[number] = frame;
                }
            }
        }

        if (race.bodyFrames != null)
        {
            foreach (Sprite frame in race.bodyFrames)
            {
                if (TryGetFrameNumber(frame, out int number))
                    framesByNumber[number] = frame;
            }
        }

        return framesByNumber;
    }

    private static AnimationClip BuildRaceClip(
        AnimationClip original,
        string rendererPath,
        Dictionary<int, Sprite> framesByNumber,
        ref int matches)
    {
        AnimationClip copy = null;
        foreach (EditorCurveBinding binding in AnimationUtility.GetObjectReferenceCurveBindings(original))
        {
            if (binding.type != typeof(SpriteRenderer) ||
                binding.path != rendererPath ||
                binding.propertyName != "m_Sprite")
                continue;

            ObjectReferenceKeyframe[] keys = AnimationUtility.GetObjectReferenceCurve(original, binding);
            bool changed = false;

            for (int i = 0; i < keys.Length; i++)
            {
                if (!TryGetFrameNumber(keys[i].value as Sprite, out int number) ||
                    !framesByNumber.TryGetValue(number, out Sprite replacement))
                    continue;

                matches++;
                if (keys[i].value == replacement)
                    continue;

                keys[i].value = replacement;
                changed = true;
            }

            if (!changed)
                continue;

            if (copy == null)
            {
                copy = Instantiate(original);
                copy.name = original.name;
            }

            AnimationUtility.SetObjectReferenceCurve(copy, binding, keys);
        }

        return copy;
    }

    private static bool TryGetFrameNumber(Sprite frame, out int number)
    {
        number = -1;
        if (frame == null)
            return false;

        string frameName = frame.name;
        int firstDigit = frameName.Length;
        while (firstDigit > 0 &&
               frameName[firstDigit - 1] >= '0' && frameName[firstDigit - 1] <= '9')
        {
            firstDigit--;
        }

        return int.TryParse(frameName.Substring(firstDigit), out number);
    }

    private static string MakeAssetName(string name, string fallback)
    {
        string sanitized = Regex.Replace(name ?? string.Empty, @"[^a-zA-Z0-9_-]+", "_");
        return string.IsNullOrEmpty(sanitized) ? fallback : sanitized;
    }
#endif
}
