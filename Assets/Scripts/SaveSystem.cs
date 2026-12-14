using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Full WebGL / Safari iOS compatible Save & Restore manager backed by PlayerPrefs JSON:
    /// - Auto-saves every 15 seconds + on every build placement, chest upgrade, chest transfer, and skill unlock
    /// - Saves Player position/yaw, Inventory slots (including Upgrade Cards & unlocked capacity),
    ///   all 6 Skill tiers, and all placed buildings (Chests with tier + stored items, Upgrade Stations)
    /// - Provides manual SAUVEGARDER and 2-click confirmed RESET buttons.
    /// </summary>
    public class SaveSystem : MonoBehaviour
    {
        public const string SAVE_PREF_KEY = "CubicTycoon_WorldSave_v1";

        [Serializable]
        public struct SavedSlotData
        {
            public int slotIndex;
            public int resourceType;
            public int count;
        }

        [Serializable]
        public class SavedBuildingData
        {
            public string buildingType; // "StorageChest" or "UpgradeStation"
            public float posX;
            public float posY;
            public float posZ;
            public float rotY;
            public int tier;            // ChestTier for chests
            public List<SavedSlotData> storedItems = new List<SavedSlotData>();
        }

        [Serializable]
        public class WorldSaveData
        {
            public int version = 1;
            public float playerX;
            public float playerY;
            public float playerZ;
            public float playerYaw;
            public int unlockedSkillTiers;
            public int inventoryMaxSlots = InventorySystem.BASE_SLOTS;
            public int selectedSlotIndex;
            public List<SavedSlotData> inventorySlots = new List<SavedSlotData>();
            public List<SavedBuildingData> buildings = new List<SavedBuildingData>();
        }

        public static SaveSystem Instance { get; private set; }

        [Header("Core References")]
        public PlayerFPSController playerController;
        public InventorySystem inventory;
        public SkillTreeManager skillTree;
        public PlayerMining playerMining;

        [Header("Buildable Prefabs for Restoration")]
        public GameObject storageChestPrefab;
        public GameObject upgradeStationPrefab;

        [Header("Manual Save & Reset UI")]
        public Button saveButton;
        public Button resetButton;
        public Text resetButtonLabel;

        [Header("Auto-Save Tuning")]
        [SerializeField] private float autoSaveInterval = 15f;

        private Vector3 _defaultSpawnPos;
        private float _defaultSpawnYaw;
        private float _autoSaveTimer;
        private bool _awaitingResetConfirm;
        private float _resetConfirmTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            ResolveReferences();
            if (playerController != null)
            {
                _defaultSpawnPos = playerController.transform.position;
                _defaultSpawnYaw = playerController.transform.eulerAngles.y;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void ResolveReferences()
        {
            if (playerController == null) playerController = FindAnyObjectByType<PlayerFPSController>();
            if (inventory == null) inventory = FindAnyObjectByType<InventorySystem>();
            if (skillTree == null) skillTree = FindAnyObjectByType<SkillTreeManager>();
            if (playerMining == null) playerMining = FindAnyObjectByType<PlayerMining>();
        }

        private void Start()
        {
            ResolveReferences();

            if (saveButton != null)
                saveButton.onClick.AddListener(OnManualSaveClicked);

            if (resetButton != null)
                resetButton.onClick.AddListener(OnResetClicked);

            // Auto-load saved world state on launch if present
            if (HasSaveData())
            {
                LoadNow();
            }
        }

        private void Update()
        {
            _autoSaveTimer += Time.deltaTime;
            if (_autoSaveTimer >= autoSaveInterval)
            {
                _autoSaveTimer = 0f;
                SaveNow(showToast: false);
            }

            if (_awaitingResetConfirm)
            {
                _resetConfirmTimer -= Time.deltaTime;
                if (_resetConfirmTimer <= 0f)
                {
                    _awaitingResetConfirm = false;
                    if (resetButtonLabel != null) resetButtonLabel.text = "RESET";
                }
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus) SaveNow(showToast: false);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SaveNow(showToast: false);
        }

        public static bool HasSaveData()
        {
            return PlayerPrefs.HasKey(SAVE_PREF_KEY) && !string.IsNullOrEmpty(PlayerPrefs.GetString(SAVE_PREF_KEY, ""));
        }

        public static void RequestImmediateSave()
        {
            if (Instance != null) Instance.SaveNow(showToast: false);
        }

        public void OnManualSaveClicked()
        {
            SaveNow(showToast: true);
        }

        public void OnResetClicked()
        {
            if (!_awaitingResetConfirm)
            {
                _awaitingResetConfirm = true;
                _resetConfirmTimer = 3.5f;
                if (resetButtonLabel != null) resetButtonLabel.text = "CONFIRMER ?";
                if (playerMining != null)
                    playerMining.ShowExternalToast("Cliquez encore sur RESET pour tout effacer !", new Color(1.0f, 0.45f, 0.30f));
                return;
            }

            _awaitingResetConfirm = false;
            if (resetButtonLabel != null) resetButtonLabel.text = "RESET";
            ResetSaveAndWorld();
        }

        public string SaveNow(bool showToast = false)
        {
            ResolveReferences();
            var data = new WorldSaveData();

            if (playerController != null)
            {
                Vector3 p = playerController.transform.position;
                data.playerX = p.x;
                data.playerY = p.y;
                data.playerZ = p.z;
                data.playerYaw = playerController.transform.eulerAngles.y;
            }

            if (skillTree != null)
            {
                data.unlockedSkillTiers = skillTree.UnlockedTierCount;
            }

            if (inventory != null)
            {
                data.inventoryMaxSlots = inventory.MaxSlots;
                data.selectedSlotIndex = inventory.SelectedSlotIndex;
                int cap = inventory.ResourceSlotCapacity;
                for (int i = 0; i < cap; i++)
                {
                    var st = inventory.GetResourceSlot(i);
                    if (st.hasItem && st.count > 0)
                    {
                        data.inventorySlots.Add(new SavedSlotData
                        {
                            slotIndex = i,
                            resourceType = (int)st.resourceType,
                            count = st.count
                        });
                    }
                }
            }

            // Save all placed StorageChests (with tier & stored contents)
            var chests = FindObjectsByType<StorageChest>();
            for (int i = 0; i < chests.Length; i++)
            {
                var c = chests[i];
                if (c == null) continue;
                var b = new SavedBuildingData
                {
                    buildingType = "StorageChest",
                    posX = c.transform.position.x,
                    posY = c.transform.position.y,
                    posZ = c.transform.position.z,
                    rotY = c.transform.eulerAngles.y,
                    tier = (int)c.CurrentTier
                };
                int cCap = c.SlotCapacity;
                for (int s = 0; s < cCap; s++)
                {
                    var st = c.GetSlot(s);
                    if (st.hasItem && st.count > 0)
                    {
                        b.storedItems.Add(new SavedSlotData
                        {
                            slotIndex = s,
                            resourceType = (int)st.resourceType,
                            count = st.count
                        });
                    }
                }
                data.buildings.Add(b);
            }

            // Save all placed UpgradeStations
            var stations = FindObjectsByType<UpgradeStation>();
            for (int i = 0; i < stations.Length; i++)
            {
                var st = stations[i];
                if (st == null) continue;
                data.buildings.Add(new SavedBuildingData
                {
                    buildingType = "UpgradeStation",
                    posX = st.transform.position.x,
                    posY = st.transform.position.y,
                    posZ = st.transform.position.z,
                    rotY = st.transform.eulerAngles.y,
                    tier = 0
                });
            }

            string json = JsonUtility.ToJson(data);
            PlayerPrefs.SetString(SAVE_PREF_KEY, json);
            PlayerPrefs.Save();
            _autoSaveTimer = 0f;

            if (showToast && playerMining != null)
                playerMining.ShowExternalToast("Partie sauvegardée !", new Color(0.45f, 1.0f, 0.58f));

            return json;
        }

        public bool LoadNow()
        {
            ResolveReferences();
            if (!HasSaveData()) return false;

            string json = PlayerPrefs.GetString(SAVE_PREF_KEY, "");
            if (string.IsNullOrEmpty(json)) return false;

            WorldSaveData data;
            try
            {
                data = JsonUtility.FromJson<WorldSaveData>(json);
            }
            catch
            {
                return false;
            }
            if (data == null) return false;

            // 1. Restore Player position & yaw safely
            if (playerController != null)
            {
                var cc = playerController.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerController.transform.position = new Vector3(data.playerX, data.playerY, data.playerZ);
                playerController.transform.rotation = Quaternion.Euler(0f, data.playerYaw, 0f);
                if (cc != null) cc.enabled = true;
            }

            // 2. Restore Skill Tree unlocked tiers
            if (skillTree != null)
            {
                skillTree.SetUnlockedTierCountFromSave(data.unlockedSkillTiers);
            }

            // 3. Restore Inventory capacity & exact slots
            if (inventory != null)
            {
                inventory.SetCapacity(Mathf.Max(InventorySystem.BASE_SLOTS, data.inventoryMaxSlots));
                inventory.ClearAllResourceSlots();
                if (data.inventorySlots != null)
                {
                    for (int i = 0; i < data.inventorySlots.Count; i++)
                    {
                        var sl = data.inventorySlots[i];
                        inventory.SetResourceSlotRaw(sl.slotIndex, (ResourceType)sl.resourceType, sl.count);
                    }
                }
                inventory.RefreshAllUI();
                inventory.SelectSlot(Mathf.Clamp(data.selectedSlotIndex, 0, inventory.MaxSlots - 1));
            }

            // 4. Destroy any currently placed buildings before spawning saved ones
            DestroyAllPlacedBuildings();

            if (data.buildings != null)
            {
                for (int i = 0; i < data.buildings.Count; i++)
                {
                    var b = data.buildings[i];
                    Vector3 pos = new Vector3(b.posX, b.posY, b.posZ);
                    Quaternion rot = Quaternion.Euler(0f, b.rotY, 0f);

                    if (b.buildingType == "StorageChest" && storageChestPrefab != null)
                    {
                        GameObject go = Instantiate(storageChestPrefab, pos, rot);
                        go.name = "StorageChest_Saved";
                        var chest = go.GetComponent<StorageChest>();
                        if (chest != null)
                        {
                            chest.RestoreFromSave((ChestTier)Mathf.Clamp(b.tier, 0, 3), b.storedItems);
                        }
                    }
                    else if (b.buildingType == "UpgradeStation" && upgradeStationPrefab != null)
                    {
                        GameObject go = Instantiate(upgradeStationPrefab, pos, rot);
                        go.name = "UpgradeStation_Saved";
                    }
                }
            }

            return true;
        }

        public void ResetSaveAndWorld()
        {
            ResolveReferences();
            SkillTreeManager.CloseAllMenusExcept(null);

            PlayerPrefs.DeleteKey(SAVE_PREF_KEY);
            PlayerPrefs.DeleteKey("CubicTycoon_UnlockedSkillTierCount");
            PlayerPrefs.Save();

            DestroyAllPlacedBuildings();

            if (skillTree != null)
                skillTree.ResetProgressForTest();

            if (inventory != null)
            {
                inventory.ClearAllResourceSlots();
                inventory.SetCapacity(InventorySystem.BASE_SLOTS);
                inventory.SelectSlot(0);
            }

            if (playerController != null)
            {
                var cc = playerController.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerController.transform.position = _defaultSpawnPos;
                playerController.transform.rotation = Quaternion.Euler(0f, _defaultSpawnYaw, 0f);
                if (cc != null) cc.enabled = true;
            }

            if (playerMining != null)
                playerMining.ShowExternalToast("Progression réinitialisée !", new Color(1.0f, 0.78f, 0.28f));
        }

        public void DestroyAllPlacedBuildings()
        {
            var chests = FindObjectsByType<StorageChest>();
            for (int i = 0; i < chests.Length; i++)
            {
                if (chests[i] == null) continue;
                chests[i].gameObject.SetActive(false);
                Destroy(chests[i].gameObject);
            }

            var stations = FindObjectsByType<UpgradeStation>();
            for (int i = 0; i < stations.Length; i++)
            {
                if (stations[i] == null) continue;
                stations[i].gameObject.SetActive(false);
                Destroy(stations[i].gameObject);
            }
        }
    }
}
