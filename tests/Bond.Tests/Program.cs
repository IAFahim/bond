using System;
using System.Diagnostics;

namespace Bond.Tests
{
    static class Program
    {
        static int ran;

        static void Run(string name, Action test)
        {
            int before = T.Failures, checksBefore = T.Checks;
            Stopwatch watch = Stopwatch.StartNew();
            try { test(); }
            catch (Exception e) { T.Begin(name); T.Check(false, "threw " + e.GetType().Name + ": " + e.Message + "\n" + e.StackTrace); }
            ran++;
            Console.WriteLine((T.Failures == before ? "  ok    " : "  FAIL  ") + name.PadRight(52) + (T.Checks - checksBefore).ToString("N0").PadLeft(12) + " checks " + watch.ElapsedMilliseconds.ToString().PadLeft(6) + " ms");
        }

        static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "bench") { Bench.Run(); return T.Failures == 0 ? 0 : 1; }
            Console.WriteLine("layer alone, against its slow form");
            Run("portable Lego rules", ExportTests.PlaygroundRule);
            Run("scene physics rules", ExportTests.ScenePhysicsRules);
            Run("journal", AloneTests.Journal_matches_slow_form);
            Run("ledger", AloneTests.Ledger_matches_slow_form);
            Run("name table", AloneTests.NameTable_matches_slow_form);
            Run("chunk mask", AloneTests.ChunkMask_matches_slow_form);
            Run("reactor conditions", AloneTests.Reactor_conditions_match_bigint);
            Run("reactor disarm identity and reuse", AloneTests.Reactor_disarm_requires_the_exact_definition_and_grant);
            Run("edge sort", AloneTests.Edges_sort_is_stable);
            Run("numbers and layouts", AloneTests.Numbers_cross_the_boundary_once);

            Console.WriteLine("stories with numbers worked out by hand");
            Run("stat grant with a duration", ScenarioTests.Stat_grant_lasts_exactly_its_frames);
            Run("flag grant and its edges", ScenarioTests.Flag_grant_and_its_edges);
            Run("revoke, undo, stop switch", ScenarioTests.Revoke_undo_and_stop_switch);
            Run(nameof(ScenarioTests.Shadowing_a_direct_close_never_journals_it), ScenarioTests.Shadowing_a_direct_close_never_journals_it);
            Run("revoke all goes oldest first, in chunks", ScenarioTests.Revoke_all_goes_oldest_first);
            Run("the low-health rule as a reactor", ScenarioTests.The_low_health_rule_as_a_reactor);
            Run("jump while sliding", ScenarioTests.Jump_while_sliding);
            Run("a stat change on a whole chunk", ScenarioTests.A_stat_change_on_a_whole_chunk);
            Run("admission is default deny", ScenarioTests.Admission_is_default_deny);
            Run("confidence, confirm, modes, rate", ScenarioTests.Confidence_confirm_modes_and_rate);
            Run("masks: many units, one op", ScenarioTests.Masks_reach_many_units_with_one_op);
            Run("depth cap cuts a reaction chain", ScenarioTests.A_reaction_chain_is_cut_at_the_depth_cap);
            Run("depth marks follow a changed history", ScenarioTests.Depth_marks_follow_a_changed_history);
            Run("depth marks reach the oldest rewind frame", ScenarioTests.Depth_marks_reach_the_oldest_frame_a_rewind_accepts);
            Run("a rule effect takes the verb's default shape", ScenarioTests.A_rule_effect_takes_the_verbs_default_shape);
            Run("a repeated != is one condition", ScenarioTests.A_repeated_condition_is_one_condition);
            Run("revoke all names another issuer only when trusted", ScenarioTests.Revoke_all_names_another_issuer_only_when_trusted);
            Run("undo takes back the clause said last", ScenarioTests.Undo_takes_back_the_clause_said_last);
            Run("a frame past the window is a bad argument", ScenarioTests.A_frame_past_the_window_is_a_bad_argument_not_a_full_journal);
            Run("a pending confirm keeps its units", ScenarioTests.A_pending_confirm_keeps_the_units_it_read_back);
            Run("the replay log sees every op once", ScenarioTests.The_log_sees_every_command_op_once);
            Run("a full frame moves the whole command", ScenarioTests.A_full_frame_moves_the_whole_command);
            Run("an untracked grant is not applied", ScenarioTests.A_grant_that_cannot_be_tracked_is_not_applied);
            Run("host ops and host grants", ScenarioTests.Host_ops_and_host_grants);
            Run("omitted host Arg1", ScenarioTests.Omitted_host_arg1_does_not_reuse_a_previous_value);
            Run("a verb that ends itself leaves no grant", ScenarioTests.A_verb_that_ends_itself_leaves_no_grant);
            Run("reactors are grants", ScenarioTests.Reactors_are_grants);
            Run("a definition is taken exactly when its rules allow it", DefinitionTests.A_definition_is_taken_exactly_when_its_rules_allow_it);
            Run(nameof(PendingConfirmTests.Shadowing_a_confirmation_never_journals_it), PendingConfirmTests.Shadowing_a_confirmation_never_journals_it);
            Run(nameof(PendingConfirmTests.Shadow_keeps_confirmation_cancellation_and_expiry), PendingConfirmTests.Shadow_keeps_confirmation_cancellation_and_expiry);
            Run("a unit set is held only while its confirm waits", PendingConfirmTests.A_unit_set_is_held_only_while_its_confirm_waits);
            Run("expired pending masks release at deadline", PendingConfirmTests.Expired_unit_sets_release_at_the_first_invalid_frame);
            Run("expired pending input does not resurrect", PendingConfirmTests.Expired_unconfirmed_input_does_not_resurrect_on_rewind);

            Console.WriteLine("the claims of the plan");
            Run("P1   replay needs only the journal", PropertyTests.Replay_needs_only_the_journal);
            Run("P1b  arrival order and time do not matter", PropertyTests.Arrival_order_and_time_do_not_matter);
            Run("     input delay changes when, not what", PropertyTests.Input_delay_changes_when_not_what);
            Run("P10  rewind and replay equals straight", PropertyTests.Rewind_and_replay_equals_straight);
            Run("P10b late command plus rewind equals on time", PropertyTests.A_late_command_plus_rewind_equals_on_time);
            Run("P6   a revoked grant leaves no trace", PropertyTests.A_revoked_grant_leaves_no_trace);
            Run("P3   lowering is total and inside limits", PropertyTests.Lowering_is_total_and_inside_the_limits);
            Run("P3   hostile remote ops cannot break apply", PropertyTests.Hostile_ops_from_elsewhere_cannot_break_apply);
            Run("P4   warm frames allocate nothing", PropertyTests.Warm_frames_allocate_nothing);

            Console.WriteLine("static checks on rule conditions");
            Run("rules a designer would write", ConditionTests.Rules_a_designer_would_write);
            Run("exact on small boxes (brute force)", ConditionTests.Exact_on_small_boxes);
            Run("never wrong on large ranges", ConditionTests.Never_wrong_on_large_ranges);

            Console.WriteLine("rules: from clauses to a live, checked rule");
            Run("a sentence becomes a live rule", RuleTests.A_sentence_becomes_a_live_rule);
            Run("canonical form (brute force)", RuleTests.Canonical_form_matches_brute_force);
            Run("rule text round trips", RuleTests.Rule_text_round_trips);
            Run("rule words round trip", RuleTests.Rule_words_round_trip);
            Run("value edges in text and words", RuleTests.Value_edges_read_and_write);
            Run("rule words scratch", RuleTests.Rule_words_bounds_and_failure_allocation);
            Run("spoken targets: a name the sentence says", SpokenTargetTests.A_name_the_sentence_says_beats_a_generic_my_target);
            Run("spoken targets against their slow form", SpokenTargetTests.Spoken_targets_match_their_slow_form);
            Run("spoken targets allocate nothing", SpokenTargetTests.Spoken_targets_allocate_nothing);
            Run("spoken numbers become digits", SpokenNumberTests.Spoken_numbers_become_digits_and_names_stay);
            Run("generated cases agree with the matcher", RuleTests.Generated_cases_agree_with_the_matcher);
            Run("loop check (brute force)", RuleTests.Loop_check_matches_brute_force);
            Run("the cap cuts only real chains", ChainTests.The_cap_cuts_only_real_chains);
            Run("a loop through a held close is found and never cut", ChainTests.A_loop_through_a_held_close_is_found_and_never_cut);
            Run("a proven rule set is never cut", ChainTests.A_proven_rule_set_is_never_cut);
            Run("rewind keeps the marks exact", ChainTests.Rewind_keeps_the_marks_exact);
            Run("P4   rule code allocates nothing", ChainTests.Rule_code_allocates_nothing);
            Run("host ports and wire codec", AloneTests.Host_ports_and_wire_codec);
            Run("chunkmask tail and scalar differential", AloneTests.ChunkMask_words_and_foreach_differential);

            Run(nameof(CorrectnessTests.ExpiryOrdersSelectedEntriesIncludingWheelCollisions), CorrectnessTests.ExpiryOrdersSelectedEntriesIncludingWheelCollisions);
            Run(nameof(CorrectnessTests.RewindKeepsDerivedCapacity), CorrectnessTests.RewindKeepsDerivedCapacity);
            Run(nameof(CorrectnessTests.RewindKeepsLedgerCapacity), CorrectnessTests.RewindKeepsLedgerCapacity);
            Run(nameof(CorrectnessTests.RemoteOpForTheCompletedFrameIsLate), CorrectnessTests.RemoteOpForTheCompletedFrameIsLate);
            Run(nameof(CorrectnessTests.OnceFireAndDisarmShareCapacity), CorrectnessTests.OnceFireAndDisarmShareCapacity);
            Run(nameof(CorrectnessTests.RejectedAdmissionsKeepTokensAndIds), CorrectnessTests.RejectedAdmissionsKeepTokensAndIds);
            Run(nameof(CorrectnessTests.FullFrameKeepsPendingConfirmation), CorrectnessTests.FullFrameKeepsPendingConfirmation);
            Run(nameof(CorrectnessTests.QueuedDerivedArmKeepsItsDefinition), CorrectnessTests.QueuedDerivedArmKeepsItsDefinition);
            Run(nameof(CorrectnessTests.ReserveDoesNotBlockCommandsWithoutGrants), CorrectnessTests.ReserveDoesNotBlockCommandsWithoutGrants);
            Run(nameof(CorrectnessTests.OnceTargetsAreIndependentOfOtherArrivalOrder), CorrectnessTests.OnceTargetsAreIndependentOfOtherArrivalOrder);
            Run(nameof(CorrectnessTests.ObserveRejectsOtherOutOfOrder), CorrectnessTests.ObserveRejectsOtherOutOfOrder);
            Run(nameof(CorrectnessTests.HeldRuleClosesOnlyItsOwnGrant), CorrectnessTests.HeldRuleClosesOnlyItsOwnGrant);
            Run(nameof(CorrectnessTests.StateHashIncludesMaskedGrantMembershipNotPoolId), CorrectnessTests.StateHashIncludesMaskedGrantMembershipNotPoolId);
            Run(nameof(CorrectnessTests.HeldOnceWaitsForItsOwnEnd), CorrectnessTests.HeldOnceWaitsForItsOwnEnd);
            Run(nameof(CorrectnessTests.HeldStartAndEndInTheSameFrame), CorrectnessTests.HeldStartAndEndInTheSameFrame);
            Run(nameof(CorrectnessTests.PhysicsEdgesFireAndCloseHeldGrants), CorrectnessTests.PhysicsEdgesFireAndCloseHeldGrants);
            Run(nameof(CorrectnessTests.PyPortsHaveTheirOwnRange), CorrectnessTests.PyPortsHaveTheirOwnRange);
            Run(nameof(CorrectnessTests.ImportedMaskedCloseKeepsFrameWeight), CorrectnessTests.ImportedMaskedCloseKeepsFrameWeight);
            Run(nameof(CorrectnessTests.InvalidSetupDoesNotAllocateJournals), CorrectnessTests.InvalidSetupDoesNotAllocateJournals);
            Run(nameof(CorrectnessTests.ASetupIsTakenExactlyWhenItsFramesFitTheWindow), CorrectnessTests.ASetupIsTakenExactlyWhenItsFramesFitTheWindow);

            Console.WriteLine();
            Console.WriteLine(T.Failures == 0
                ? "Bond.Tests: all green (" + ran + " tests, " + T.Checks.ToString("N0") + " checks)"
                : "Bond.Tests: " + T.Failures + " FAILED checks");
            return T.Failures == 0 ? 0 : 1;
        }
    }
}
