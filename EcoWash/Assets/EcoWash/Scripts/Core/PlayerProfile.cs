using System;
using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    [Serializable]
    public class MachineRecord
    {
        public string machineId;
        public int timesRestored;
        public int bestEcoScore;
        public string bestGrade = "-";
    }

    /// <summary>Persistent career data, saved as JSON in PlayerPrefs.</summary>
    [Serializable]
    public class PlayerProfile
    {
        const string Key = "EcoWash.Profile.v1";

        public int credits = 2500;
        public int jobsCompleted;
        public float totalFreshLiters;
        public float totalRecycledLiters;
        public float totalLitersSaved;      // vs. the conventional-wash estimate
        public float communityLiters;       // your contribution to the division challenge
        public int communityTiersClaimed;
        public int communitySeason = 1;
        public int communitySeasonStartJobs;
        public float ecoReputation;         // rolling average eco score 0-100
        public List<string> ownedUpgrades = new List<string>();
        public List<MachineRecord> machines = new List<MachineRecord>();
        public bool seenTutorial;

        public bool Owns(UpgradeEffect effect, GameDatabase db)
        {
            foreach (var id in ownedUpgrades)
            {
                var u = db.Upgrade(id);
                if (u != null && u.effect == effect) return true;
            }
            return false;
        }

        public bool Owns(string upgradeId) => ownedUpgrades.Contains(upgradeId);

        public MachineRecord Record(string machineId)
        {
            var r = machines.Find(m => m.machineId == machineId);
            if (r == null)
            {
                r = new MachineRecord { machineId = machineId };
                machines.Add(r);
            }
            return r;
        }

        public static PlayerProfile Load()
        {
            try
            {
                if (PlayerPrefs.HasKey(Key))
                {
                    var p = JsonUtility.FromJson<PlayerProfile>(PlayerPrefs.GetString(Key));
                    if (p != null) return p;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[EcoWash] Could not read save, starting fresh: " + e.Message);
            }
            return new PlayerProfile();
        }

        public void Save()
        {
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
        }

        public static void Reset()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
        }
    }
}
