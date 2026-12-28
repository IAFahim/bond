using System.Collections.Generic;
using Bond.Lego;
using Bond.Unity.SvLego;
using Needle;
using NUnit.Framework;
using UnityEngine;

namespace Bond.Unity.SvNeedle.Tests
{
    public sealed class BondSvNeedleEditModeTests
    {
        const int Beast = 2, Vampire = 4, Tank = 7, Dummy = 0;

        static BondGeneratedCommand Call(string tool, string argumentsJson)
        {
            Assert.That(BondGeneratedCommands.TryBind(new FunctionCall(tool, argumentsJson), out BondGeneratedCommand command), Is.True, tool + " " + argumentsJson);
            return command;
        }

        [Test]
        public void RecordedNeedleCallsGoThroughTheConfidenceGateIntoSv()
        {
            using var s = new BondSvLegoSession(ScriptableObject.CreateInstance<BondSvLegoWorldSettings>());
            var readBack = new List<string>();

            int beastHealth = s.Health(Beast);
            AdmitResult unsure = BondSvLegoSpeech.Speak(s, "hit the beast for 30", new[] { Call("hit", "{\"target\":\"beast\",\"amount\":30}") }, 0.62f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(unsure.Verdict, Is.EqualTo(Verdict.NeedsConfirm), "a player's call at 0.62 sits between askAt and acceptAt for a Low-risk verb");
            Assert.That(readBack[0], Does.Contain("hit 30 on beast").And.Contain("NeedsConfirm"), readBack[0]);
            s.Step(); s.Step();
            Assert.That(s.Health(Beast), Is.EqualTo(beastHealth), "nothing happens before the confirm");
            Assert.That(s.Confirm(BondSvLegoSession.Player).Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step(); s.Step();
            Assert.That(s.Health(Beast), Is.LessThan(beastHealth), "the named unit was hit after the confirm, not the HUD's target");

            readBack.Clear();
            int tankHealth = s.Health(Tank);
            AdmitResult sure = BondSvLegoSpeech.Speak(s, "hit my target for 10", new[] { Call("hit", "{\"target\":\"my_target\",\"amount\":10}") }, 0.93f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(sure.Verdict, Is.EqualTo(Verdict.Accepted), readBack[0]);
            Assert.That(readBack[0], Does.Contain("on tank"));
            s.Step(); s.Step();
            Assert.That(s.Health(Tank), Is.LessThan(tankHealth), "my_target is the unit the HUD points at");

            readBack.Clear();
            AdmitResult low = BondSvLegoSpeech.Speak(s, "hit my target for 10", new[] { Call("hit", "{\"target\":\"my_target\",\"amount\":10}") }, 0.005f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(low.Verdict, Is.EqualTo(Verdict.Rejected));
            Assert.That(low.Reason, Is.EqualTo(Reason.LowConfidence));

            readBack.Clear();
            AdmitResult nobody = BondSvLegoSpeech.Speak(s, "hit the orc boss for 10", new[] { Call("hit", "{\"target\":\"orc boss\",\"amount\":10}") }, 0.93f, BondSvLegoSession.Designer, Tank, Dummy, readBack);
            Assert.That(nobody.Verdict, Is.EqualTo(Verdict.Rejected), "a name no unit has is refused, never guessed");
            Assert.That(readBack[0], Does.Contain("a name no unit has"), readBack[0]);

            readBack.Clear();
            int vampireHealth = s.Health(Vampire), tankBefore = s.Health(Tank);
            AdmitResult corrected = BondSvLegoSpeech.Speak(s, "hit the vampire for 20", new[] { Call("hit", "{\"target\":\"my_target\",\"amount\":20}") }, 0.5f, BondSvLegoSession.Designer, Tank, Dummy, readBack);
            Assert.That(corrected.Verdict, Is.EqualTo(Verdict.Accepted), readBack[0]);
            Assert.That(readBack[0], Does.Contain("on vampire").And.Contain("the sentence names the unit"), "Needle's my_target is corrected to the unit the words name: " + readBack[0]);
            s.Step(); s.Step();
            Assert.That(s.Health(Vampire), Is.LessThan(vampireHealth), "the vampire was hit");
            Assert.That(s.Health(Tank), Is.EqualTo(tankBefore), "not the HUD's target");

            AdmitResult none = BondSvLegoSpeech.Speak(s, "what time is it", new BondGeneratedCommand[0], 0.9f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(none.Verdict, Is.EqualTo(Verdict.Rejected));
        }

        static BondGeneratedRuleCommand RuleCall(string tool, string argumentsJson)
        {
            Assert.That(BondGeneratedRuleCommands.TryBind(new FunctionCall(tool, argumentsJson), out BondGeneratedRuleCommand command), Is.True, tool + " " + argumentsJson);
            return command;
        }

        [Test]
        public void ARuleSaidInPartsIsReadBackAndArmedOnConfirm()
        {
            using var s = new BondSvLegoSession(ScriptableObject.CreateInstance<BondSvLegoWorldSettings>());
            var readBack = new List<string>();
            var sink = default(BondSaySink);
            BondSvLegoSpeech.SpeakRule(s, ref sink, new[] { RuleCall("rule_when", "{\"trigger\":\"input_jump_button\"}") }, 0.9f, BondSvLegoSession.Designer, readBack);
            BondSvLegoSpeech.SpeakRule(s, ref sink, new[] { RuleCall("rule_then", "{\"verb\":\"heal\",\"amount\":15}") }, 0.9f, BondSvLegoSession.Designer, readBack);
            BondSvLegoSpeech.SpeakRule(s, ref sink, new[] { RuleCall("rule_done", "{}") }, 0.9f, BondSvLegoSession.Designer, readBack);
            Assert.That(readBack[0], Does.Contain("added to the rule"), readBack[0]);
            Assert.That(readBack[2], Does.Contain("rule ready: WHEN input JumpButton THEN heal 15"), readBack[2]);
            Assert.That(s.ArmedRules(), Is.Empty, "nothing is armed before confirm");

            AdmitResult armed = BondSvLegoSpeech.SpeakRule(s, ref sink, new[] { RuleCall("rule_confirm", "{}") }, 0.9f, BondSvLegoSession.Designer, readBack);
            Assert.That(armed.Verdict, Is.EqualTo(Verdict.Accepted), readBack[3]);
            Assert.That(s.ArmedRules(), Is.Empty, "confirm queues the grant for the next frame");
            s.Step();
            Assert.That(s.ArmedRules().Count, Is.EqualTo(1));
            Assert.That(s.ArmedRules()[0].Text, Does.StartWith("WHEN input JumpButton THEN heal 15"));

            readBack.Clear();
            BondSvLegoSpeech.SpeakRule(s, ref sink, new[] { RuleCall("rule_when", "{\"trigger\":\"event_low_health\"}"), RuleCall("rule_cancel", "{}"), RuleCall("rule_done", "{}") }, 0.9f, BondSvLegoSession.Designer, readBack);
            Assert.That(readBack[2], Does.Contain("not finished"), readBack[2]);
        }

        [Test]
        public void ThePlayerSchemaHasEverySpokenVerbAndNoRuleTools()
        {
            string schema = System.Text.Encoding.UTF8.GetString(BondGeneratedCommands.Schema.ToArray());
            Assert.That(BondGeneratedCommands.ToolCount, Is.EqualTo(11));
            Assert.That(schema, Does.Not.Contain("rule_"));
            foreach (string verb in new[] { "hit", "heal", "fire_hit", "boost_power", "stun", "play_tl", "place_aura", "play_motion", "revoke_power", "undo", "revoke_all" })
                Assert.That(schema, Does.Contain("\"" + verb + "\""), verb);
            foreach (string verb in new[] { "stop_tl", "stop_motion", "remove_aura", "move_aura", "set_aura_gain", "launch", "shove", "phase", "slow_time", "teleport", "pause_tl", "resume_tl", "reverse_tl", "seek_tl" })
                Assert.That(schema, Does.Not.Contain("\"" + verb + "\""), verb + " is a button, rule and clip verb, not a spoken one");
        }
    }
}
