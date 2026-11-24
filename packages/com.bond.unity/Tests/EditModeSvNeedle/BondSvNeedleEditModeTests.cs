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
        const int Beast = 2, Tank = 7, Dummy = 0;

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
            AdmitResult unsure = BondSvLegoSpeech.Speak(s, new[] { Call("hit", "{\"target\":\"beast\",\"amount\":30}") }, 0.62f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(unsure.Verdict, Is.EqualTo(Verdict.NeedsConfirm), "a player's call at 0.62 sits between askAt and acceptAt for a Low-risk verb");
            Assert.That(readBack[0], Does.Contain("hit 30 on beast").And.Contain("NeedsConfirm"), readBack[0]);
            s.Step(); s.Step();
            Assert.That(s.Health(Beast), Is.EqualTo(beastHealth), "nothing happens before the confirm");
            Assert.That(s.Confirm(BondSvLegoSession.Player).Verdict, Is.EqualTo(Verdict.Accepted));
            s.Step(); s.Step();
            Assert.That(s.Health(Beast), Is.LessThan(beastHealth), "the named unit was hit after the confirm, not the HUD's target");

            readBack.Clear();
            int tankHealth = s.Health(Tank);
            AdmitResult sure = BondSvLegoSpeech.Speak(s, new[] { Call("hit", "{\"target\":\"my_target\",\"amount\":10}") }, 0.93f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(sure.Verdict, Is.EqualTo(Verdict.Accepted), readBack[0]);
            Assert.That(readBack[0], Does.Contain("on tank"));
            s.Step(); s.Step();
            Assert.That(s.Health(Tank), Is.LessThan(tankHealth), "my_target is the unit the HUD points at");

            readBack.Clear();
            AdmitResult low = BondSvLegoSpeech.Speak(s, new[] { Call("hit", "{\"target\":\"my_target\",\"amount\":10}") }, 0.1f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(low.Verdict, Is.EqualTo(Verdict.Rejected));
            Assert.That(low.Reason, Is.EqualTo(Reason.LowConfidence));

            readBack.Clear();
            AdmitResult nobody = BondSvLegoSpeech.Speak(s, new[] { Call("hit", "{\"target\":\"orc boss\",\"amount\":10}") }, 0.93f, BondSvLegoSession.Designer, Tank, Dummy, readBack);
            Assert.That(nobody.Verdict, Is.EqualTo(Verdict.Rejected), "a name no unit has is refused, never guessed");
            Assert.That(readBack[0], Does.Contain("a name no unit has"), readBack[0]);

            AdmitResult none = BondSvLegoSpeech.Speak(s, new BondGeneratedCommand[0], 0.9f, BondSvLegoSession.Player, Tank, Dummy, readBack);
            Assert.That(none.Verdict, Is.EqualTo(Verdict.Rejected));
        }

        [Test]
        public void ThePlayerSchemaHasEveryPlayerVerbAndNoRuleTools()
        {
            string schema = System.Text.Encoding.UTF8.GetString(BondGeneratedCommands.Schema.ToArray());
            Assert.That(BondGeneratedCommands.ToolCount, Is.EqualTo(11));
            Assert.That(schema, Does.Not.Contain("rule_"));
            foreach (string verb in new[] { "hit", "heal", "fire_hit", "boost_power", "stun", "undo" })
                Assert.That(schema, Does.Contain("\"" + verb + "\""), verb);
        }
    }
}
