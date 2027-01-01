using System.Collections.Generic;
using DominoRush.Core.Config;

namespace DominoRush.Features.Kingdom
{
    public sealed class LandmarkProgress
    {
        public string id;
        public string name;
        public int[] steps;
        public int step;
        public bool damaged;
        public int damagedAtMinute;
    }

    public sealed class KingdomUpgradeResult
    {
        public bool ok;
        public string error;
        public int landmarkIndex;
        public string landmarkId;
        public int previousStep;
        public int newStep;
        public int cost;
        public int shields;
        public int dust;
        public bool landmarkCompleted;
        public bool worldCompleted;
        public bool repaired;
        public string worldId;
    }

    public sealed class WorldProgress
    {
        public string id;
        public string name;
        public readonly List<LandmarkProgress> Landmarks = new List<LandmarkProgress>();

        public bool IsComplete
        {
            get
            {
                if (Landmarks.Count == 0) return false;
                foreach (var landmark in Landmarks)
                {
                    if (landmark.step < landmark.steps.Length) return false;
                }

                return true;
            }
        }

        public int CompletedLandmarks
        {
            get
            {
                var count = 0;
                foreach (var landmark in Landmarks)
                {
                    if (landmark.step >= landmark.steps.Length) count++;
                }

                return count;
            }
        }
    }

    public sealed class KingdomState
    {
        public readonly List<WorldProgress> Worlds = new List<WorldProgress>();

        public int WorldIndex { get; private set; }

        public string WorldId => Worlds.Count == 0 ? string.Empty : Worlds[WorldIndex].id;
        public string WorldName => Worlds.Count == 0 ? string.Empty : Worlds[WorldIndex].name;
        public List<LandmarkProgress> Landmarks => Worlds.Count == 0 ? new List<LandmarkProgress>() : Worlds[WorldIndex].Landmarks;
        public bool IsComplete => Worlds.Count > 0 && Worlds[WorldIndex].IsComplete;
        // Full journeys through every world so far.
        public int Tour { get; private set; }

        public int CompletedWorlds
        {
            get
            {
                var count = Tour * Worlds.Count;
                foreach (var world in Worlds)
                {
                    if (world.IsComplete) count++;
                }

                return count;
            }
        }

        private readonly MaterialsConfig materials;
        private readonly TumbleConfig config;

        public KingdomState(TumbleConfig config)
        {
            this.config = config;
            materials = config.materials;
            if (config.worlds == null) return;
            foreach (var world in config.worlds)
            {
                var progress = new WorldProgress { id = world.id, name = world.name };
                if (world.landmarks != null)
                {
                    foreach (var landmark in world.landmarks)
                    {
                        progress.Landmarks.Add(new LandmarkProgress
                        {
                            id = landmark.id,
                            name = landmark.name,
                            steps = landmark.steps,
                            step = 0,
                            damaged = false,
                        });
                    }
                }

                Worlds.Add(progress);
            }
        }

        public void SetWorldIndex(int index)
        {
            if (index < 0 || index >= Worlds.Count) return;
            WorldIndex = index;
        }

        public bool AdvanceWorld()
        {
            if (!IsComplete) return false;
            if (WorldIndex + 1 < Worlds.Count)
            {
                WorldIndex++;
                return true;
            }

            SetTour(Tour + 1);
            WorldIndex = 0;
            foreach (var world in Worlds)
            {
                foreach (var landmark in world.Landmarks)
                {
                    landmark.step = 0;
                    landmark.damaged = false;
                }
            }

            return true;
        }

        // On a later tour every world costs what the last one did, and a little more each time.
        public void SetTour(int tour)
        {
            Tour = System.Math.Max(0, tour);
            var last = config.worlds[config.worlds.Length - 1];
            for (var w = 0; w < Worlds.Count; w++)
            {
                for (var i = 0; i < Worlds[w].Landmarks.Count; i++)
                {
                    var percent = 100L + ((((Tour - 1L) * Worlds.Count) + w + 1) * config.tour.growthPercent);
                    Worlds[w].Landmarks[i].steps = Tour == 0 ? config.worlds[w].landmarks[i].steps : System.Array.ConvertAll(last.landmarks[i].steps, s => (int)System.Math.Min(1000000000L, s * percent / 1000 * 10));
                }
            }
        }

        private int MaterialWorld => Tour > 0 ? Worlds.Count - 1 : WorldIndex;

        public int NextStepCost(int index)
        {
            if (index < 0 || index >= Landmarks.Count) return int.MaxValue;
            var landmark = Landmarks[index];
            return landmark.step >= landmark.steps.Length ? int.MaxValue : landmark.steps[landmark.step];
        }

        // Shields and dust that the next step of a landmark takes besides its coins.
        public int ShieldsFor(LandmarkProgress landmark)
        {
            return materials == null || landmark.damaged || landmark.step != materials.shieldStep ? 0 : materials.shields[MaterialWorld];
        }

        // The most dust one of the next steps takes: dust up to it is kept for building.
        public int DustGoal
        {
            get
            {
                var goal = 0;
                foreach (var landmark in Landmarks) goal = System.Math.Max(goal, DustFor(landmark));
                return goal;
            }
        }

        public int DustFor(LandmarkProgress landmark)
        {
            return materials == null || landmark.damaged || landmark.step != materials.dustStep ? 0 : materials.dust[MaterialWorld];
        }

        public int CheapestAffordableIndex(int coins, int shields, int dust)
        {
            var bestIndex = -1;
            var bestCost = int.MaxValue;
            for (var i = 0; i < Landmarks.Count; i++)
            {
                var landmark = Landmarks[i];
                if (landmark.damaged) continue;
                if (landmark.step >= landmark.steps.Length) continue;
                var cost = landmark.steps[landmark.step];
                if (cost <= coins && cost < bestCost && ShieldsFor(landmark) <= shields && DustFor(landmark) <= dust)
                {
                    bestCost = cost;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        public int CompletedLandmarks => Worlds.Count == 0 ? 0 : Worlds[WorldIndex].CompletedLandmarks;

        public KingdomUpgradeResult TryUpgrade(int index, ref int coins, int shields, int dust, int repairCoins = 100)
        {
            if (index < 0 || index >= Landmarks.Count)
            {
                return new KingdomUpgradeResult { ok = false, error = "UnknownLandmark", landmarkIndex = index };
            }

            var landmark = Landmarks[index];
            if (landmark.damaged)
            {
                var paid = System.Math.Min(coins, repairCoins);
                coins -= paid;
                landmark.damaged = false;
                return new KingdomUpgradeResult
                {
                    ok = true,
                    landmarkIndex = index,
                    landmarkId = landmark.id,
                    worldId = WorldId,
                    previousStep = landmark.step,
                    newStep = landmark.step,
                    cost = paid,
                    repaired = true,
                };
            }

            if (landmark.step >= landmark.steps.Length)
            {
                return new KingdomUpgradeResult { ok = false, error = "LimitReached", landmarkIndex = index, landmarkId = landmark.id, worldId = WorldId };
            }

            var cost = landmark.steps[landmark.step];
            if (coins < cost)
            {
                return new KingdomUpgradeResult { ok = false, error = "NotEnoughCurrency", landmarkIndex = index, landmarkId = landmark.id, cost = cost, worldId = WorldId };
            }

            var needShields = ShieldsFor(landmark);
            var needDust = DustFor(landmark);
            if (needShields > shields || needDust > dust)
            {
                return new KingdomUpgradeResult { ok = false, error = needShields > shields ? "NotEnoughShields" : "NotEnoughDust", landmarkIndex = index, landmarkId = landmark.id, cost = cost, shields = needShields, dust = needDust, worldId = WorldId };
            }

            var previousStep = landmark.step;
            coins -= cost;
            landmark.step++;
            return new KingdomUpgradeResult
            {
                ok = true,
                landmarkIndex = index,
                landmarkId = landmark.id,
                worldId = WorldId,
                previousStep = previousStep,
                newStep = landmark.step,
                cost = cost,
                shields = needShields,
                dust = needDust,
                landmarkCompleted = landmark.step >= landmark.steps.Length,
                worldCompleted = IsComplete,
            };
        }

        public bool DamageFirstBuilt(int minute, out int index)
        {
            for (var i = 0; i < Landmarks.Count; i++)
            {
                var landmark = Landmarks[i];
                if (!landmark.damaged && landmark.step > 0 && landmark.step < landmark.steps.Length)
                {
                    landmark.damaged = true;
                    landmark.damagedAtMinute = minute;
                    index = i;
                    return true;
                }
            }

            for (var i = 0; i < Landmarks.Count; i++)
            {
                var landmark = Landmarks[i];
                if (!landmark.damaged && landmark.step > 0)
                {
                    landmark.damaged = true;
                    landmark.damagedAtMinute = minute;
                    index = i;
                    return true;
                }
            }

            index = -1;
            return false;
        }
    }
}
