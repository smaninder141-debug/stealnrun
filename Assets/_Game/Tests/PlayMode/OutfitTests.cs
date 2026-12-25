using System.Collections;
using NUnit.Framework;
using StealAndRun.AI;
using StealAndRun.Heat;
using StealAndRun.Match;
using StealAndRun.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>
    /// The civilians' outfit pool (GDD §4.3, §4.5, §5, §9.1, §9.2) on the host: pedestrians share it out evenly, a
    /// clean robber wears an outfit from it exactly as a pedestrian does, the Safehouse wardrobe puts on the one
    /// picked, and a busted robber comes back in other clothes. What a non-host client sees is checked by the bots
    /// (`dev.bot = clothes` with `dev.host = guard`, `dev.bot = outfits` with `dev.host = dresser`, and
    /// `dev.bot = bust` with `dev.host = cuffer`).
    /// </summary>
    public class OutfitTests : SandboxTestBase
    {
        Mouse _mouse;
        Balance _rules;
        float _savedDownSeconds = -1f, _savedRespawnSeconds = -1f;

        static Balance Rules => MatchManager.Instance.Balance;

        [TearDown]
        public void RestoreRulesAndMouse()
        {
            if (_savedDownSeconds >= 0f) _rules.civilians.downSeconds = _savedDownSeconds;
            if (_savedRespawnSeconds >= 0f) _rules.match.robberRespawnSeconds = _savedRespawnSeconds;
            _savedDownSeconds = _savedRespawnSeconds = -1f;
            if (_mouse != null) InputSystem.RemoveDevice(_mouse);
            _mouse = null;
        }

        IEnumerator WaitForPedestrians()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && Pedestrian.All.Count >= Rules.civilians.pedestrianCount, 10f);
            Assert.AreEqual(Rules.civilians.pedestrianCount, Pedestrian.All.Count, "the spawner fills the sidewalks");
        }

        IEnumerator StartPlay()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None);
            var match = MatchManager.Instance;
            PlayerAvatar.Local.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return new WaitForSeconds(0.5f);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            Assert.AreEqual(Team.Robbers, PlayerAvatar.Local.Match.Team);
            yield return new WaitForSeconds(0.5f);
        }

        /// <summary>One notch of the mouse wheel: up is next, down is previous.</summary>
        IEnumerator Scroll(int step)
        {
            _mouse ??= InputSystem.AddDevice<Mouse>("TestMouse");
            InputSystem.QueueStateEvent(_mouse, new MouseState { scroll = new Vector2(0f, step > 0 ? 120f : -120f) });
            yield return null;
            yield return null;
        }

        static int[] Wearers(OutfitCatalog pool)
        {
            var counts = new int[pool.Count];
            foreach (var p in Pedestrian.All) counts[p.Outfit]++;
            return counts;
        }

        static int Spread(int[] counts)
        {
            int min = int.MaxValue, max = 0;
            foreach (int n in counts) { min = Mathf.Min(min, n); max = Mathf.Max(max, n); }
            return max - min;
        }

        [UnityTest]
        public IEnumerator Pedestrians_share_out_the_pool_evenly_and_are_drawn_in_their_outfits()
        {
            yield return WaitForPedestrians();
            yield return null;
            var pool = Pedestrian.All[0].Outfits;
            Assert.IsNotNull(pool);
            Assert.Greater(pool.Count, 1);
            foreach (var p in Pedestrian.All)
            {
                Assert.AreSame(pool, p.Outfits, "one pool");
                Assert.That(p.Outfit, Is.InRange(0, pool.Count - 1));
                Assert.AreEqual(pool.Get(p.Outfit).Look, p.Look, $"{p.name} is drawn in the {pool.NameOf(p.Outfit)}");
            }
            var counts = Wearers(pool);
            Assert.LessOrEqual(Spread(counts), 1, "dealt evenly: " + string.Join(", ", counts));
            foreach (int n in counts) Assert.GreaterOrEqual(n, Rules.civilians.pedestrianCount / pool.Count);
        }

        IEnumerator KnockDownAndWaitForComeBack(Pedestrian victim, int expected, string why)
        {
            int life = victim.Life, wearing = victim.Outfit;
            Assert.IsTrue(victim.TakeHit(10000f, Pedestrian.NoOne, Vector3.up, out _), "down");
            Assert.AreEqual(wearing, victim.Outfit, "down in the clothes it had on");
            yield return WaitUntil(() => victim.Life != life, 4f);
            yield return null;
            Assert.AreNotEqual(life, victim.Life, "back after the down time");
            Assert.AreEqual(expected, victim.Outfit, why);
            Assert.AreEqual(victim.Outfits.Get(victim.Outfit).Look, victim.Look, "and drawn in it");
        }

        [UnityTest]
        public IEnumerator A_pedestrian_back_as_a_new_passer_by_fills_the_least_worn_outfit()
        {
            yield return WaitForPedestrians();
            _rules = Rules;
            _savedDownSeconds = _rules.civilians.downSeconds;
            _rules.civilians.downSeconds = 1f;
            var first = Pedestrian.All[0];
            var pool = first.Outfits;
            Assert.AreEqual(0, Spread(Wearers(pool)), "40 dealt 8 ways: 5 each");

            // From the even deal its own outfit is the least worn of the others: it comes back in it.
            int own = first.Outfit;
            yield return KnockDownAndWaitForComeBack(first, own, "five of each: back in the same outfit");
            Assert.AreEqual(0, Spread(Wearers(pool)), "still 5 each");

            // One outfit short and one over: someone from the one over comes back in the short one.
            int shortOne = (own + 1) % pool.Count, overOne = (own + 2) % pool.Count;
            Pedestrian moved = null, second = null;
            foreach (var p in Pedestrian.All) if (p.Outfit == shortOne && !p.IsDown) moved = p;
            moved.ServerSetOutfit(overOne);
            var counts = Wearers(pool);
            Assert.AreEqual(4, counts[shortOne]);
            Assert.AreEqual(6, counts[overOne]);
            foreach (var p in Pedestrian.All) if (p != moved && p.Outfit == overOne && !p.IsDown) second = p;
            yield return KnockDownAndWaitForComeBack(second, shortOne, "the least worn outfit");
            Assert.AreEqual(0, Spread(Wearers(pool)), "5 each again");
        }

        [UnityTest]
        public IEnumerator A_pedestrian_redressed_by_the_server_is_redrawn()
        {
            yield return WaitForPedestrians();
            var victim = Pedestrian.All[0];
            var pool = victim.Outfits;
            int other = (victim.Outfit + 1) % pool.Count;
            victim.ServerSetOutfit(other);
            yield return null;
            Assert.AreEqual(other, victim.Outfit);
            Assert.AreEqual(pool.Get(other).Look, victim.Look, "redrawn when its outfit changes");
            victim.ServerSetOutfit(pool.Count);
            victim.ServerSetOutfit(-1);
            yield return null;
            Assert.AreEqual(other, victim.Outfit, "an outfit not in the pool is ignored");
        }

        [UnityTest]
        public IEnumerator A_clean_robber_wears_an_outfit_from_the_pool_a_hot_one_orange_and_a_cop_blue()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && HeatSystem.Instance != null
                && PlayerAvatar.Local.Match.Team != Team.None);
            yield return null;
            var avatar = PlayerAvatar.Local;
            var match = avatar.Match;
            var pool = match.Outfits;
            Assert.IsNotNull(pool);
            Assert.That(match.Outfit, Is.InRange(0, pool.Count - 1), "in an outfit from the pool from the start");
            Assert.AreEqual(Look.Plain(TeamColors.Of(match.Team)), avatar.Look, "nobody is disguised in the Lobby");

            yield return StartPlay();
            Assert.That(match.Outfit, Is.InRange(0, pool.Count - 1), "dealt an outfit for the match");
            Assert.AreEqual(pool.Get(match.Outfit).Look, avatar.Look, "a clean robber sees themself as the cops see them");
            Assert.IsFalse(avatar.NameTagShown, "no name tag over your own head");

            Assert.IsTrue(HeatSystem.Instance.ServerReportCrime(avatar, Crime.RobberyAlarm, avatar.transform.position, 1));
            yield return null;
            yield return null;
            Assert.Greater(avatar.Heat.Level, 0);
            Assert.AreEqual(Look.Plain(TeamColors.Robbers), avatar.Look, "with heat: robbers' orange, head to foot");

            avatar.Match.ServerSetTeam(Team.Cops);
            yield return null;
            yield return null;
            Assert.AreEqual(Look.Plain(TeamColors.Cops), avatar.Look, "cops are in uniform");
            avatar.Match.ServerSetTeam(Team.Robbers);
        }

        [UnityTest]
        public IEnumerator A_clean_robber_and_a_pedestrian_in_the_same_outfit_are_drawn_exactly_alike()
        {
            yield return WaitForPedestrians();
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var pedestrian = Pedestrian.All[0];
            Assert.AreSame(avatar.Match.Outfits, pedestrian.Outfits, "one pool for pedestrians and robbers");

            Alike(avatar.OutfitView.Top, pedestrian.OutfitView.Top, "top");
            Alike(avatar.OutfitView.Legs, pedestrian.OutfitView.Legs, "trousers");
            Alike(Part(avatar.OutfitView.transform, "Head"), Part(pedestrian.OutfitView.transform, "Head"), "head");

            pedestrian.ServerSetOutfit(avatar.Match.Outfit);
            yield return null;
            yield return null;
            Assert.AreEqual(pedestrian.Look, avatar.Look, $"both in the {avatar.Match.Outfits.NameOf(avatar.Match.Outfit)}");
        }

        /// <summary>A part of the body by name, at any depth (the head hangs from the torso's neck).</summary>
        static Transform Part(Transform body, string name)
        {
            foreach (var t in body.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        static void Alike(Component a, Component b, string part)
        {
            Assert.IsNotNull(a, part);
            Assert.IsNotNull(b, part);
            Assert.AreEqual(a.GetComponent<MeshFilter>().sharedMesh, b.GetComponent<MeshFilter>().sharedMesh, $"{part}: shape");
            Assert.AreEqual(a.GetComponent<Renderer>().sharedMaterial, b.GetComponent<Renderer>().sharedMaterial, $"{part}: material");
            Assert.AreEqual(a.transform.localScale, b.transform.localScale, $"{part}: size");
            // Where a part is and how it is turned is the pose: BodyAnimator moves each body from its own movement
            // (a walking pedestrian leans and bobs, a robber standing still breathes), so those differ by design.
        }

        [UnityTest]
        public IEnumerator At_the_wardrobe_the_wheel_picks_the_outfit_not_the_gun_and_the_change_puts_it_on()
        {
            Wardrobe wardrobe = null;
            yield return WaitUntil(() => (wardrobe = Object.FindAnyObjectByType<Wardrobe>()) != null && wardrobe.IsSpawned);
            yield return StartPlay();
            var avatar = PlayerAvatar.Local;
            var match = avatar.Match;
            var pool = match.Outfits;
            var weapons = avatar.Weapons;

            // Control: anywhere else the wheel switches weapons.
            Assert.AreEqual(-1, weapons.EquippedIndex);
            yield return Scroll(1);
            Assert.AreNotEqual(-1, weapons.EquippedIndex, "away from the wardrobe, the wheel draws a gun");
            weapons.Equip(-1);
            yield return null;

            Assert.IsTrue(HeatSystem.Instance.ServerReportCrime(avatar, Crime.RobberyAlarm, avatar.transform.position, 2));
            yield return null;
            int worn = match.Outfit, offered = match.WardrobePick;
            Assert.AreNotEqual(worn, offered, "never offered the outfit worn");
            Assert.AreEqual(OutfitMath.ChangeInto(worn, -1, pool.Count), offered, "the next one after the outfit worn");

            // Arriving with the wheel turning: the interactor runs before the weapons, so on the very frame the robber
            // reaches the wardrobe the notch already picks an outfit and draws no gun.
            avatar.Motor.Teleport(wardrobe.Front + Vector3.up * 0.1f, Quaternion.LookRotation(wardrobe.transform.position - wardrobe.Front));
            yield return Scroll(1);
            Assert.IsTrue(ReferenceEquals(wardrobe, avatar.Interactor.Current), "a hunted robber at the wardrobe is offered a change");
            Assert.IsTrue(avatar.Interactor.TakesNextPrevious);
            int expected = OutfitMath.Step(offered, worn, 1, pool.Count);
            Assert.AreEqual(expected, match.WardrobePick, "wheel up on arrival: the next outfit");
            Assert.AreEqual(-1, weapons.EquippedIndex, "and no gun drawn");
            yield return Scroll(-1);
            Assert.AreEqual(offered, match.WardrobePick, "and back down");
            StringAssert.Contains($"change into the {pool.NameOf(offered)}", wardrobe.Prompt(avatar));

            yield return Scroll(1);
            Assert.AreEqual(expected, match.WardrobePick, "wheel up: the next outfit");
            Assert.AreEqual(-1, weapons.EquippedIndex, "and no gun drawn");
            yield return Scroll(1);
            yield return Scroll(-1);
            yield return Scroll(-1);
            Assert.AreEqual(offered, match.WardrobePick, "two up, two down: back where it started");
            yield return Scroll(-1);
            expected = OutfitMath.Step(offered, worn, -1, pool.Count);
            Assert.AreEqual(expected, match.WardrobePick, "and one more down");
            Assert.AreEqual(-1, weapons.EquippedIndex);
            int picked = match.WardrobePick;
            Assert.AreEqual(picked, match.ServerWardrobePick, "the server has the pick");
            StringAssert.Contains($"change into the {pool.NameOf(picked)}", wardrobe.Prompt(avatar));

            avatar.Interactor.Hold(wardrobe, true);
            yield return new WaitForSeconds(1f);
            StringAssert.StartsWith($"Changing into the {pool.NameOf(picked)}…", wardrobe.Prompt(avatar));
            yield return WaitUntil(() => avatar.Heat.Level == 0, 4f);
            avatar.Interactor.Hold(wardrobe, false);
            yield return null;
            yield return null;
            Assert.AreEqual(0, avatar.Heat.Level, "heat cleared");
            Assert.AreEqual(picked, match.Outfit, "out in the outfit picked");
            Assert.AreEqual(pool.Get(picked).Look, avatar.Look, "and clean again: drawn in it");

            // The pick was for the outfit they went in with: next time it is the next one after the new outfit again,
            // on the server as on the owner.
            Assert.AreEqual(OutfitMath.ChangeInto(picked, -1, pool.Count), match.WardrobePick, "the pick lapsed with the change");
            Assert.AreEqual(match.WardrobePick, match.ServerWardrobePick);
        }

        [UnityTest]
        public IEnumerator A_busted_robber_lies_in_robber_colours_and_gets_up_at_the_Safehouse_in_other_clothes()
        {
            yield return StartPlay();
            _rules = Rules;
            _savedRespawnSeconds = _rules.match.robberRespawnSeconds;
            _rules.match.robberRespawnSeconds = 1.5f;
            var avatar = PlayerAvatar.Local;
            var match = avatar.Match;
            var pool = match.Outfits;
            var health = avatar.Health;
            int worn = match.Outfit;
            Assert.AreEqual(pool.Get(worn).Look, avatar.Look, "clean: in their outfit");

            // A pick made at the wardrobe, then never used.
            match.StepWardrobePick(1);
            yield return null;
            int picked = match.WardrobePick;
            Assert.AreNotEqual(OutfitMath.ChangeInto(worn, -1, pool.Count), picked);
            Assert.AreEqual(picked, match.ServerWardrobePick);

            avatar.Motor.Teleport(new Vector3(0f, 0.1f, -22f), Quaternion.identity);
            yield return new WaitForSeconds(0.3f);
            MatchManager.Instance.ServerPlayerOut(health, PlayerHealth.NoOne);
            yield return null;
            Assert.IsTrue(health.IsBusted);
            Assert.AreEqual(0, avatar.Heat.Level, "heat 0 once busted");
            Assert.AreNotEqual(worn, match.Outfit, "dealt other clothes for when they come back");
            Assert.That(match.Outfit, Is.InRange(0, pool.Count - 1));
            Assert.AreEqual(Look.Plain(TeamColors.Robbers), avatar.Look, "lying cuffed in robber colours, not in any outfit");
            Vector3 lying = avatar.transform.position;

            MatchManager.Instance.SpawnFor(match, out Vector3 safehouse, out _);
            yield return WaitUntil(() => !health.IsBusted, 5f);
            Assert.IsFalse(health.IsBusted);
            Assert.Less(Vector3.Distance(avatar.transform.position, safehouse), 1.6f, "up only once at the Safehouse");
            Assert.Greater(Vector3.Distance(lying, safehouse), 20f, "a long way from where they were caught");
            yield return null;
            Assert.AreEqual(pool.Get(match.Outfit).Look, avatar.Look, "clean again, in the new clothes");
            Assert.AreEqual(OutfitMath.ChangeInto(match.Outfit, -1, pool.Count), match.WardrobePick, "the old pick lapsed");
            Assert.AreEqual(match.WardrobePick, match.ServerWardrobePick);
        }
    }
}
