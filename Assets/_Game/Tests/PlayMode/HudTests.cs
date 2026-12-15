using System.Collections;
using NUnit.Framework;
using StealAndRun.Heat;
using StealAndRun.Loot;
using StealAndRun.Match;
using StealAndRun.Player;
using StealAndRun.UI;
using UnityEngine;
using UnityEngine.TestTools;

namespace StealAndRun.Tests
{
    /// <summary>The match HUD (GDD §11): clock, Crew Take bar, heat marks and step timer, wallet or budget, the prompt.</summary>
    public class HudTests : SandboxTestBase
    {
        [UnityTest]
        public IEnumerator The_HUD_shows_the_clock_the_Crew_Take_heat_money_and_the_prompt()
        {
            yield return WaitUntil(() => MatchManager.Instance != null && PlayerAvatar.Local.Match.Team != Team.None && LootBag.All.Count >= 4);
            var match = MatchManager.Instance;
            var avatar = PlayerAvatar.Local;
            var hud = Object.FindAnyObjectByType<GameHud>();
            Assert.IsNotNull(hud, "on the match object");
            yield return null;
            Assert.AreEqual("LOBBY", hud.ClockText);
            Assert.AreEqual("", hud.TakeText, "no Crew Take in the warm-up");

            avatar.Match.RequestReadyRpc(true);
            yield return null;
            match.RequestStartRpc();
            yield return WaitUntil(() => match.Phase == MatchPhase.Prep);
            yield return null;
            StringAssert.StartsWith("GET READY", hud.ClockText);
            match.ServerSkipPhase();
            yield return WaitUntil(() => match.Phase == MatchPhase.Play);
            yield return null;

            StringAssert.IsMatch(@"^\d+:\d\d$", hud.ClockText, "minutes:seconds");
            Assert.AreEqual("CREW TAKE  $0 / $24,000", hud.TakeText);
            Assert.AreEqual(0f, hud.TakeFill, 0.001f);
            Assert.AreEqual("clean", hud.HeatText);
            Assert.AreEqual(0, hud.HeatMarksLit);
            Assert.AreEqual("WALLET  $0", hud.MoneyText);

            match.ServerFenced(avatar.Match, 6000);
            HeatSystem.Instance.ServerSetLevel(avatar, 2, avatar.transform.position);
            yield return null;
            Assert.AreEqual("CREW TAKE  $6,000 / $24,000", hud.TakeText);
            Assert.AreEqual(0.25f, hud.TakeFill, 0.001f, "a quarter of the way");
            Assert.AreEqual("WALLET  $6,000", hud.MoneyText);
            Assert.AreEqual(2, hud.HeatMarksLit);
            StringAssert.StartsWith("hunted · next drop in 24 s", hud.HeatText, "12 s x heat 2 for the first step");
            StringAssert.EndsWith("no fences", hud.HeatText, "heat 2");

            // The prompt: next to a bag.
            LootBag cash = null;
            foreach (var b in LootBag.All) if (b.Category == LootCategory.Cash && b.Source == null) cash = b;
            avatar.Motor.Teleport(cash.transform.position + new Vector3(0f, -0.2f, -1.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual(cash.Prompt(avatar), hud.PromptText);
            StringAssert.Contains("pick up", hud.PromptText);
            avatar.Motor.Teleport(cash.transform.position + new Vector3(0f, 0f, -12f), Quaternion.identity);
            yield return new WaitForSeconds(0.4f);
            Assert.AreEqual("", hud.PromptText, "nothing in reach: no prompt");

            // A cop sees the department's budget instead.
            avatar.Match.ServerSetTeam(Team.Cops);
            yield return null;
            Assert.AreEqual("DEPARTMENT  $0", hud.MoneyText);
            Assert.AreEqual(0, hud.HeatMarksLit);
            avatar.Match.ServerSetTeam(Team.Robbers);
        }
    }
}
