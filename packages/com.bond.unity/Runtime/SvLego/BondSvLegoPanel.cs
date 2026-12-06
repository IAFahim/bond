using System;
using System.Collections.Generic;
using System.Text;
using Bond.Lego;
using Bond.Unity.Sv;
using UnityEngine;
using UnityEngine.UIElements;

namespace Bond.Unity.SvLego
{
    /// <summary>
    /// The playground HUD, built in code on the package's stylesheet.
    ///   top:    frame, sv digest, rule fires, run/pause, one step, speed, rewind and replay, go back, reset
    ///   left:   the units with their sv values; click one to make it the target
    ///   middle: say a command (verb buttons, issuer, confidence, amount, frames), press an input, confirm
    ///   right:  type a rule (exact text or words), check it, arm it; arm a pack rule; armed rules with revoke
    ///   bottom: the trace: verdicts, fires, rewinds
    /// </summary>
    public sealed class BondSvLegoPanel
    {
        readonly BondSvLegoPlayground pg;
        VisualElement root;
        Label frameLabel, digestLabel, firesLabel, pendingLabel, resultLabel, exactLabel, wordsLabel, summaryLabel, speedLabel;
        Button runButton;
        ScrollView unitList, armedList, traceList;
        readonly List<Button> unitRows = new List<Button>();
        TextField ruleField, amountField, framesField;
        SliderInt confidence;
        DropdownField issuer, speaker;
        BondSvRuleCheck lastCheck;
        VisualElement rightColumn;
        string armedKey = "";
        long traceSeen = -1;
        float sinceRefresh;

        public BondSvLegoPanel(BondSvLegoPlayground playground)
        {
            pg = playground;
        }

        BondSvLegoSession S => pg.Session;

        // Exposed for tests and for anyone driving the HUD from code.
        public VisualElement Root => root;
        public string ResultText => resultLabel?.text ?? "";
        public string ExactText => exactLabel?.text ?? "";
        public string WordsText => wordsLabel?.text ?? "";
        public string FrameText => frameLabel?.text ?? "";
        public int UnitRowCount => unitRows.Count;

        public void Build(VisualElement host, StyleSheet style)
        {
            Clear();
            root = new VisualElement { name = "bond-sv-root" };
            root.AddToClassList("bond-root");
            if (style != null) root.styleSheets.Add(style);
            host.Add(root);

            // ---- top bar
            var bar = Row("bond-bar");
            bar.Add(Text("BOND × SV · LEGO PLAYGROUND", "bond-title"));
            frameLabel = Text("FRAME 0", "bond-metric");
            digestLabel = Text("SV DIGEST", "bond-metric");
            digestLabel.AddToClassList("bond-hash");
            firesLabel = Text("FIRES 0", "bond-metric");
            pendingLabel = Text("", "bond-metric");
            bar.Add(frameLabel); bar.Add(digestLabel); bar.Add(firesLabel); bar.Add(pendingLabel);
            bar.Add(Box("bond-sv-gap"));
            runButton = SmallButton("Pause", () => { S.Driver.Paused = !S.Driver.Paused; });
            bar.Add(runButton);
            bar.Add(SmallButton("Step", () => { S.Driver.Paused = true; S.Step(); }));
            speedLabel = Text(Mathf.RoundToInt(S.Driver.StepsPerSecond) + " fps", "bond-metric-small");
            int fastest = Mathf.Max(1, Mathf.Max(S.Settings.FastestStepsPerSecond, Mathf.RoundToInt(S.Driver.StepsPerSecond)));
            var speed = new SliderInt(1, fastest) { value = Mathf.RoundToInt(S.Driver.StepsPerSecond), name = "speed" };
            speed.AddToClassList("bond-sv-speed");
            speed.RegisterValueChangedCallback(e => { S.Driver.StepsPerSecond = e.newValue; });
            bar.Add(speed); bar.Add(speedLabel);
            int rewindFrames = S.Settings.RewindFrames;
            bar.Add(SmallButton("Rewind " + rewindFrames + " & replay", () => S.RewindAndReplay(rewindFrames)));
            bar.Add(SmallButton("Back " + rewindFrames, () => { if (S.GoBack(rewindFrames)) S.Driver.Paused = true; }));
            bar.Add(SmallButton("Reset", () => pg.ResetWorld()));
            root.Add(bar);

            // ---- body: a left column, the scene in the middle, a right column
            var body = Box("bond-sv-body");
            root.Add(body);
            var left = Box("bond-sv-left");
            var gap = Box("bond-sv-gap");
            gap.pickingMode = PickingMode.Ignore;
            var right = Box("bond-sv-right");
            rightColumn = right;
            body.Add(left); body.Add(gap); body.Add(right);

            // units
            var units = Panel();
            units.Add(Text("UNITS (sv Lego pack) - click to target", "bond-section"));
            unitList = Scroll("bond-sv-units");
            for (int i = 0; i < S.Units.Count; i++)
            {
                int index = i;
                var b = new Button(() => pg.Target = index) { name = "unit-" + i };
                b.AddToClassList("bond-btn-sm");
                b.AddToClassList("bond-sv-unit-row");
                unitRows.Add(b);
                unitList.Add(b);
            }
            units.Add(unitList);
            var speakerNames = new List<string>();
            foreach (LegoUnit u in S.Units) speakerNames.Add(u.Name);
            speaker = new DropdownField("Speaker") { name = "speaker", choices = speakerNames };
            if (speakerNames.Count != 0) speaker.index = pg.Speaker;
            speaker.RegisterValueChangedCallback(_ => pg.Speaker = speaker.index);
            units.Add(Field(speaker));
            left.Add(units);

            // commands
            var say = Panel();
            say.Add(Text("SAY A COMMAND (to the target)", "bond-section"));
            issuer = new DropdownField("Issuer", new List<string>(BondSvLegoSession.IssuerNames), pg.Issuer);
            issuer.RegisterValueChangedCallback(_ => pg.Issuer = (ushort)Math.Max(0, issuer.index));
            say.Add(Field(issuer));
            confidence = new SliderInt("Confidence (bp)", 0, 10000) { value = pg.ConfidenceBp, showInputField = true };
            confidence.RegisterValueChangedCallback(e => pg.ConfidenceBp = e.newValue);
            confidence.AddToClassList("bond-sv-confidence");
            say.Add(Field(confidence));
            amountField = new TextField("Amount") { name = "command-amount" };
            framesField = new TextField("Duration (simulation frames)") { name = "command-duration" };
            amountField.AddToClassList("bond-sv-number"); framesField.AddToClassList("bond-sv-number");
            say.Add(Field(amountField));
            say.Add(Field(framesField));
            say.Add(Wrapped(Text("Leave Amount or Duration blank to use the command's default.", "bond-metric-small")));
            var verbs = Box("bond-sv-verbs");
            var grants = Box("bond-sv-verbs");
            for (int v = 0; v < S.Verbs.Count; v++)
            {
                string name = S.Verbs[v];
                Recipe recipe = S.RecipeOf((ushort)v);
                if (recipe == Recipe.ArmReactor) continue;
                if (recipe == Recipe.Undo || recipe == Recipe.RevokeAll)
                {
                    bool last = recipe == Recipe.Undo;
                    var grantButton = SmallButton(last ? "Remove My Last Active Grant" : "Remove All My Active Grants",
                        () => SendVerb(name, 0, 0));
                    grantButton.name = "verb-" + name;
                    grantButton.tooltip = last
                        ? "Removes the latest active boost or rule granted by this issuer. Damage and healing stay in the simulation."
                        : "Removes all active boosts and rules granted by this issuer. Damage and healing stay in the simulation.";
                    grants.Add(grantButton);
                    continue;
                }
                var b = SmallButton(name + " (" + S.RiskOf((ushort)v) + ")", () => SayVerb(name));
                b.name = "verb-" + name;
                b.AddToClassList("bond-sv-verb");
                verbs.Add(b);
            }
            say.Add(verbs);
            say.Add(Text("INPUTS (rules can trigger on these)", "bond-section"));
            var inputs = Row("bond-row");
            foreach (string input in S.InputNames())
            {
                string captured = input;
                inputs.Add(SmallButton("Press " + input, () => S.PressInput(captured, pg.Target)));
            }
            say.Add(inputs);
            var pending = Row("bond-row");
            var confirm = new Button(() => Show(S.Confirm(pg.Issuer))) { text = "Confirm pending" };
            confirm.AddToClassList("bond-btn"); confirm.AddToClassList("bond-btn-confirm");
            var cancel = new Button(() => S.Cancel(pg.Issuer)) { text = "Cancel pending" };
            cancel.AddToClassList("bond-btn"); cancel.AddToClassList("bond-btn-cancel");
            pending.Add(confirm); pending.Add(cancel);
            say.Add(pending);
            resultLabel = Wrapped(Text("Pick a target above, then a verb.", "bond-code"));
            say.Add(resultLabel);
            left.Add(say);

            var grantPanel = Panel();
            grantPanel.Add(Text("ISSUER GRANTS", "bond-section"));
            grantPanel.Add(grants);
            left.Add(grantPanel);

            // rules
            var rules = Panel();
            rules.Add(Text("RULES (exact text or words)", "bond-section"));
            ruleField = new TextField { multiline = true, value = S.Settings.StarterRule ?? "", name = "rule" };
            ruleField.AddToClassList("bond-sv-rule-field");
            rules.Add(ruleField);
            var ruleButtons = Row("bond-row");
            var check = new Button(() => CheckRule()) { text = "Check" };
            check.AddToClassList("bond-btn");
            var arm = new Button(() => ArmRule()) { text = "Arm rule" };
            arm.AddToClassList("bond-btn"); arm.AddToClassList("bond-btn-primary");
            ruleButtons.Add(check); ruleButtons.Add(arm);
            rules.Add(ruleButtons);
            exactLabel = Wrapped(Text("", "bond-code"));
            wordsLabel = Wrapped(Text("", "bond-words"));
            summaryLabel = Wrapped(Text("", "bond-loop-ok"));
            rules.Add(exactLabel); rules.Add(wordsLabel); rules.Add(summaryLabel);
            rules.Add(Text("PACK RULES (rules.bond.json)", "bond-section"));
            var presets = Scroll("bond-sv-presets");
            for (int i = 0; i < BondGeneratedRules.Count; i++)
            {
                int index = i;
                var row = Row("bond-grant-row");
                var label = Wrapped(Text(BondGeneratedRules.Words[i], "bond-trace-label"));
                row.Add(label);
                row.Add(SmallButton("Arm", () => { Show(S.ArmPackRule(index, out _)); ruleField.value = BondGeneratedRules.Texts[index]; CheckRule(); }));
                presets.Add(row);
            }
            rules.Add(presets);
            rules.Add(Text("ARMED RULES", "bond-section"));
            armedList = Scroll("bond-sv-armed");
            rules.Add(armedList);
            right.Add(rules);

            // ---- the trace, under the rules
            var bottom = Panel();
            bottom.Add(Text("TRACE", "bond-section"));
            traceList = Scroll("bond-sv-trace");
            bottom.Add(traceList);
            right.Add(bottom);

            Refresh(1f);
        }

        public VisualElement AddPanelAtTopRight(string title)
        {
            var panel = Panel();
            panel.Add(Text(title, "bond-section"));
            rightColumn?.Insert(0, panel);
            return panel;
        }

        public void Clear()
        {
            rightColumn = null;
            root?.RemoveFromHierarchy();
            root = null;
            unitRows.Clear();
            armedKey = "";
            traceSeen = -1;
        }

        // ------------------------------------------------------------------ actions

        public void SayVerb(string verb)
        {
            if (!TryReadNumber(amountField?.value, out int amount))
            {
                resultLabel.text = "Enter a whole number, or leave Amount blank to use the command’s default.";
                return;
            }
            if (!TryReadNumber(framesField?.value, out int frames))
            {
                resultLabel.text = "Enter a whole number, or leave Duration blank to use the command’s default.";
                return;
            }
            SendVerb(verb, amount, frames);
        }

        void SendVerb(string verb, int amount, int frames)
        {
            Show(S.Say(verb, pg.Target, amount, frames, pg.Issuer, pg.ConfidenceBp, pg.Speaker));
        }

        public void SetRuleText(string text)
        {
            if (ruleField != null) ruleField.value = text;
        }

        public BondSvRuleCheck CheckRule()
        {
            lastCheck = S.CheckRule(ruleField != null ? ruleField.value : "");
            exactLabel.text = lastCheck.Ok ? lastCheck.Exact : "";
            wordsLabel.text = lastCheck.Ok ? lastCheck.Words : "";
            summaryLabel.text = lastCheck.Summary;
            summaryLabel.EnableInClassList("bond-loop-ok", lastCheck.Ok && !lastCheck.HasLoop);
            summaryLabel.EnableInClassList("bond-loop-bad", !lastCheck.Ok || lastCheck.HasLoop);
            return lastCheck;
        }

        public AdmitResult ArmRule()
        {
            BondSvRuleCheck c = CheckRule();
            AdmitResult r = S.ArmRule(ruleField.value, pg.Issuer, pg.ConfidenceBp);
            if (c.Ok) Show(r);
            return r;
        }

        void Show(AdmitResult r)
        {
            if (resultLabel == null) return;
            string what = r.Verdict == Verdict.Accepted ? "Accepted" : r.Verdict == Verdict.NeedsConfirm ? "Needs confirm: press Confirm pending" : "Rejected: " + r.Reason;
            resultLabel.text = what + (r.Verdict == Verdict.Accepted && r.Grants > 0 ? " (grant " + r.FirstGrant + ")" : "");
        }

        // ------------------------------------------------------------------ refresh

        public void Refresh(float dt)
        {
            if (root == null || S == null) return;
            sinceRefresh += dt;
            if (sinceRefresh < 0.1f) return;
            sinceRefresh = 0f;

            var d = S.Driver;
            frameLabel.text = "FRAME " + d.Frame;
            digestLabel.text = "SV " + S.World.LastDigest.ToString("X16");
            firesLabel.text = "FIRES " + d.FiresTotal;
            pendingLabel.text = S.HasPending(pg.Issuer) ? "PENDING CONFIRM" : "";
            runButton.text = d.Paused ? "Run" : "Pause";
            speedLabel.text = Mathf.RoundToInt(d.StepsPerSecond) + " fps";

            var sb = new StringBuilder(96);
            for (int i = 0; i < unitRows.Count; i++)
            {
                sb.Clear();
                sb.Append(i == pg.Target ? "▶ " : "   ").Append(S.Units[i].Name).Append("  HP ").Append(S.Health(i)).Append('/').Append(S.MaxHealth(i))
                  .Append("  SH ").Append(S.Shield(i)).Append("  PW ").Append(S.Power(i));
                if (S.Level(i, LegoPackSv.Event.LowHealth)) sb.Append("  [LowHealth]");
                if (S.Level(i, LegoPackSv.Event.Stunned)) sb.Append("  [Stunned]");
                if (S.Level(i, LegoPackSv.Event.Dead)) sb.Append("  [Dead]");
                unitRows[i].text = sb.ToString();
            }

            List<(uint Grant, string Text)> armed = S.ArmedRules();
            var key = new StringBuilder();
            foreach (var a in armed) key.Append(a.Grant).Append(';');
            if (key.ToString() != armedKey)
            {
                armedKey = key.ToString();
                armedList.Clear();
                foreach (var a in armed)
                {
                    uint grant = a.Grant;
                    var row = Row("bond-grant-row");
                    var label = Wrapped(Text("#" + grant + "  " + a.Text, "bond-trace-label"));
                    row.Add(label);
                    row.Add(SmallButton("Revoke", () => Show(S.Revoke(grant))));
                    armedList.Add(row);
                }
                if (armed.Count == 0) armedList.Add(Text("none: arm a rule above", "bond-trace-label"));
            }

            IReadOnlyList<BondSvTraceLine> trace = d.Trace;
            if (d.NotesWritten != traceSeen || (trace.Count > 0 && traceList.childCount == 0))
            {
                traceSeen = d.NotesWritten;
                traceList.Clear();
                for (int i = trace.Count - 1; i >= 0 && i >= trace.Count - 40; i--)
                    traceList.Add(Text("[" + trace[i].Frame + "] " + trace[i].Text, "bond-trace-label"));
            }
        }

        // ------------------------------------------------------------------ pieces

        static bool TryReadNumber(string text, out int value)
        {
            value = 0;
            return string.IsNullOrWhiteSpace(text) || int.TryParse(text, out value);
        }

        static Label Text(string text, string cls)
        {
            var l = new Label(text);
            l.AddToClassList(cls);
            return l;
        }

        static VisualElement Row(string cls)
        {
            var r = new VisualElement();
            r.AddToClassList(cls);
            r.style.flexDirection = FlexDirection.Row;
            return r;
        }

        static VisualElement Panel()
        {
            var p = new VisualElement();
            p.AddToClassList("bond-panel");
            p.AddToClassList("bond-sv-panel");
            return p;
        }

        static VisualElement Box(string cls)
        {
            var box = new VisualElement();
            box.AddToClassList(cls);
            return box;
        }

        static Label Wrapped(Label l)
        {
            l.AddToClassList("bond-sv-wrap");
            return l;
        }

        static T Field<T>(T field) where T : VisualElement
        {
            field.AddToClassList("bond-sv-field");
            return field;
        }

        static ScrollView Scroll(string cls)
        {
            var s = new ScrollView();
            s.AddToClassList("bond-scroll");
            s.AddToClassList(cls);
            return s;
        }

        static Button SmallButton(string text, Action click)
        {
            var b = new Button(click) { text = text };
            b.AddToClassList("bond-btn-sm");
            return b;
        }
    }
}
