using System.Collections.Generic;
using UnityEngine;

namespace EcoWash
{
    /// <summary>
    /// "Operation Clear Water": the whole restoration division pools the fresh water it
    /// saves toward a shared goal, like real-world community conservation campaigns.
    /// Other technicians are simulated (offline game) and progress as you complete jobs.
    /// </summary>
    public static class CommunityChallenge
    {
        public struct Entry
        {
            public string callsign;
            public float liters;
            public bool isPlayer;
        }

        static readonly (string name, float perJob)[] Crew =
        {
            ("Tech Okafor", 520f),
            ("Tech Lindqvist", 430f),
            ("Tech Ramos", 610f),
            ("Tech Haruka", 380f),
            ("Tech Mbeki", 470f),
        };

        public static readonly float[] TierFractions = { 0.25f, 0.5f, 1f };
        public static readonly int[] TierRewards = { 400, 900, 2000 };
        public static readonly string[] TierNames = { "Leak Patrol", "Reclaim Crew", "Clear Water Champions" };

        public static List<Entry> Leaderboard(PlayerProfile p)
        {
            int jobs = Mathf.Max(0, p.jobsCompleted - p.communitySeasonStartJobs);
            var list = new List<Entry>();
            for (int i = 0; i < Crew.Length; i++)
            {
                // deterministic wobble so the crew does not move in lock-step
                float wobble = 0.75f + 0.5f * Mathf.PerlinNoise(i * 3.1f, jobs * 0.37f + p.communitySeason);
                list.Add(new Entry { callsign = Crew[i].name, liters = Crew[i].perJob * (jobs + 1) * wobble });
            }
            list.Add(new Entry { callsign = "You", liters = p.communityLiters, isPlayer = true });
            list.Sort((a, b) => b.liters.CompareTo(a.liters));
            return list;
        }

        public static float Total(PlayerProfile p)
        {
            float t = 0;
            foreach (var e in Leaderboard(p)) t += e.liters;
            return t;
        }

        /// <summary>Adds the player's contribution and pays out any tiers reached. Returns credits awarded.</summary>
        public static int Contribute(PlayerProfile p, float litersSaved, float goal)
        {
            p.communityLiters += litersSaved;
            int reward = 0;
            float frac = Total(p) / goal;
            while (p.communityTiersClaimed < TierFractions.Length && frac >= TierFractions[p.communityTiersClaimed])
            {
                reward += TierRewards[p.communityTiersClaimed];
                p.communityTiersClaimed++;
            }
            if (p.communityTiersClaimed >= TierFractions.Length)
            {
                // goal met: a new season begins
                p.communitySeason++;
                p.communityTiersClaimed = 0;
                p.communityLiters = 0;
                p.communitySeasonStartJobs = p.jobsCompleted;
            }
            p.credits += reward;
            return reward;
        }
    }
}
