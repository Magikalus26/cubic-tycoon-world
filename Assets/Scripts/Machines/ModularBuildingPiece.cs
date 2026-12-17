using System;
using System.Collections.Generic;
using UnityEngine;

namespace CubicTycoon
{
    public enum ModularPieceKind
    {
        FloorWood   = 0,
        FloorStone  = 1,
        WallWood    = 2,
        WallStone   = 3,
        DoorFrame   = 4,
        Door        = 5,
        WindowFrame = 6
    }

    /// <summary>
    /// Modular PBR architectural building block snapped to the 1m x 1m world grid:
    /// - Floors (Wood/Stone 1x1x0.16m), Walls (Wood/Stone 1x2.5x0.24m), DoorFrame, Interactive Door, WindowFrame.
    /// - Interactive Door swings smoothly (0 <-> 92 deg) on DoorHingePivot via E / INTERAGIR with wooden latch SFX
    ///   and walkable open doorway colliders!
    /// - GPU Instancing compatible & registered in ActivePieces for zero-GC grid snapping & SaveSystem persistence.
    /// </summary>
    public class ModularBuildingPiece : MonoBehaviour
    {
        public static readonly List<ModularBuildingPiece> ActivePieces = new List<ModularBuildingPiece>(256);

        public ModularPieceKind pieceKind = ModularPieceKind.FloorWood;
        public bool IsDoorOpen { get; private set; }

        public bool IsFloor   => pieceKind == ModularPieceKind.FloorWood || pieceKind == ModularPieceKind.FloorStone;
        public bool IsWall    => pieceKind == ModularPieceKind.WallWood  || pieceKind == ModularPieceKind.WallStone;
        public bool IsOpening => pieceKind == ModularPieceKind.DoorFrame || pieceKind == ModularPieceKind.Door || pieceKind == ModularPieceKind.WindowFrame;
        public bool IsDoor    => pieceKind == ModularPieceKind.Door;

        private Transform _doorHinge;
        private float _currentDoorAngle;
        private float _targetDoorAngle;
        private AudioSource _audioSource;
        private static AudioClip _sharedDoorClip;

        private void Awake()
        {
            gameObject.layer = 0;
            DismantleableBuilding.EnsureOn(gameObject);
            EnsureColliders();
            if (IsDoor) ResolveDoorHinge();
        }

        private void OnEnable()
        {
            if (!ActivePieces.Contains(this)) ActivePieces.Add(this);
        }

        private void OnDisable()
        {
            ActivePieces.Remove(this);
        }

        private void ResolveDoorHinge()
        {
            if (_doorHinge != null) return;
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.IndexOf("DoorHingePivot", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _doorHinge = t;
                    break;
                }
            }
            if (_doorHinge != null && _doorHinge.GetComponent<BoxCollider>() == null)
            {
                var leafCol = _doorHinge.gameObject.AddComponent<BoxCollider>();
                leafCol.center = new Vector3(0.37f, 1.05f, 0f);
                leafCol.size = new Vector3(0.74f, 2.08f, 0.12f);
                _doorHinge.gameObject.layer = 0;
            }
        }

        private void EnsureColliders()
        {
            // DoorFrame & Door use open-walkthrough jamb/header colliders so player can walk cleanly through!
            if (pieceKind == ModularPieceKind.DoorFrame || pieceKind == ModularPieceKind.Door)
            {
                var rootBox = GetComponent<BoxCollider>();
                if (rootBox != null) Destroy(rootBox);
                EnsureChildBox("Col_LeftJamb",  new Vector3(-0.44f, 1.06f, 0f), new Vector3(0.12f, 2.12f, 0.26f));
                EnsureChildBox("Col_RightJamb", new Vector3( 0.44f, 1.06f, 0f), new Vector3(0.12f, 2.12f, 0.26f));
                EnsureChildBox("Col_Header",    new Vector3( 0.00f, 2.31f, 0f), new Vector3(1.00f, 0.38f, 0.26f));
                return;
            }

            var col = GetComponent<BoxCollider>();
            if (col == null) col = gameObject.AddComponent<BoxCollider>();
            col.isTrigger = false;

            if (IsFloor)
            {
                col.center = new Vector3(0f, 0.08f, 0f);
                col.size = new Vector3(1.00f, 0.16f, 1.00f);
            }
            else
            {
                // WallWood, WallStone, WindowFrame
                col.center = new Vector3(0f, 1.25f, 0f);
                col.size = new Vector3(1.00f, 2.50f, 0.24f);
            }
        }

        private void EnsureChildBox(string childName, Vector3 center, Vector3 size)
        {
            Transform tr = transform.Find(childName);
            GameObject go;
            if (tr == null)
            {
                go = new GameObject(childName);
                go.transform.SetParent(transform, false);
                go.layer = 0;
            }
            else go = tr.gameObject;

            var bc = go.GetComponent<BoxCollider>();
            if (bc == null) bc = go.AddComponent<BoxCollider>();
            bc.center = center;
            bc.size = size;
            bc.isTrigger = false;
        }

        private void Update()
        {
            if (!IsDoor || _doorHinge == null) return;
            if (Mathf.Abs(_currentDoorAngle - _targetDoorAngle) > 0.05f)
            {
                _currentDoorAngle = Mathf.MoveTowards(_currentDoorAngle, _targetDoorAngle, 340f * Time.deltaTime);
                _doorHinge.localRotation = Quaternion.Euler(0f, _currentDoorAngle, 0f);
            }
        }

        public void ToggleDoor(bool save = true)
        {
            if (!IsDoor) return;
            SetDoorOpen(!IsDoorOpen, playSound: true, save: save);
        }

        public void SetDoorOpen(bool open, bool playSound = false, bool save = false)
        {
            if (!IsDoor) return;
            ResolveDoorHinge();
            IsDoorOpen = open;
            _targetDoorAngle = open ? 92f : 0f;
            if (!playSound)
            {
                _currentDoorAngle = _targetDoorAngle;
                if (_doorHinge != null) _doorHinge.localRotation = Quaternion.Euler(0f, _currentDoorAngle, 0f);
            }
            else
            {
                PlayWoodDoorSound(open);
            }
            if (save) SaveSystem.RequestImmediateSave();
        }

        private void PlayWoodDoorSound(bool opening)
        {
            if (_sharedDoorClip == null) _sharedDoorClip = BuildWoodDoorClip();
            if (_audioSource == null)
            {
                _audioSource = GetComponent<AudioSource>();
                if (_audioSource == null) _audioSource = gameObject.AddComponent<AudioSource>();
                _audioSource.spatialBlend = 0.7f;
                _audioSource.playOnAwake = false;
            }
            _audioSource.pitch = opening ? 1.06f : 0.88f;
            _audioSource.PlayOneShot(_sharedDoorClip, 0.55f);
        }

        private static AudioClip BuildWoodDoorClip()
        {
            const int sr = 22050;
            const float dur = 0.22f;
            int len = Mathf.RoundToInt(sr * dur);
            float[] data = new float[len];
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / sr;
                // Soft wooden creak sweep + crisp latch click
                float creakFreq = Mathf.Lerp(165f, 240f, t / dur);
                float creak = Mathf.Sin(2f * Mathf.PI * creakFreq * t) * Mathf.Exp(-t * 10f) * 0.35f;
                float latch = (t < 0.03f) ? Mathf.Sin(2f * Mathf.PI * 620f * t) * Mathf.Exp(-t * 80f) * 0.55f : 0f;
                data[i] = Mathf.Clamp(creak + latch, -0.95f, 0.95f);
            }
            var clip = AudioClip.Create("WoodDoorLatchSFX", len, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        public string GetDoorInteractionPrompt()
        {
            return IsDoorOpen ? "Porte (Ouverte — Fermer) [E / INTERAGIR]" : "Porte (Fermée — Ouvrir) [E / INTERAGIR]";
        }

        public static string GetDisplayName(ModularPieceKind kind)
        {
            switch (kind)
            {
                case ModularPieceKind.FloorWood:   return "Sol Bois";
                case ModularPieceKind.FloorStone:  return "Sol Pierre";
                case ModularPieceKind.WallWood:    return "Mur Bois";
                case ModularPieceKind.WallStone:   return "Mur Pierre";
                case ModularPieceKind.DoorFrame:   return "Cadre Porte";
                case ModularPieceKind.Door:        return "Porte";
                case ModularPieceKind.WindowFrame: return "Fenêtre";
                default:                           return "Structure";
            }
        }

        public static string GetShortChipLabel(ModularPieceKind kind)
        {
            switch (kind)
            {
                case ModularPieceKind.FloorWood:   return "SOL BOIS";
                case ModularPieceKind.FloorStone:  return "SOL PIERRE";
                case ModularPieceKind.WallWood:    return "MUR BOIS";
                case ModularPieceKind.WallStone:   return "MUR PIERRE";
                case ModularPieceKind.Door:        return "PORTE";
                case ModularPieceKind.DoorFrame:   return "CADRE";
                case ModularPieceKind.WindowFrame: return "FENÊTRE";
                default:                           return "BLOC";
            }
        }

        public static List<ResourceCost> GetPieceCosts(ModularPieceKind kind)
        {
            switch (kind)
            {
                case ModularPieceKind.FloorWood:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Wood, 1) };
                case ModularPieceKind.FloorStone:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Stone, 1) };
                case ModularPieceKind.WallWood:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Wood, 2) };
                case ModularPieceKind.WallStone:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Stone, 2) };
                case ModularPieceKind.DoorFrame:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Wood, 2) };
                case ModularPieceKind.Door:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Wood, 3), new ResourceCost(ResourceType.IronIngot, 1) };
                case ModularPieceKind.WindowFrame:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Wood, 2), new ResourceCost(ResourceType.Glass, 1) };
                default:
                    return new List<ResourceCost> { new ResourceCost(ResourceType.Wood, 1) };
            }
        }
    }
}
