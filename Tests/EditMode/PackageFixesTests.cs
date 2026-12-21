using System.Collections.Generic;
using System.Text.RegularExpressions;
using BehaviourFSM.Editor;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace BehaviourFSM.Tests
{
    /// <summary>
    /// Tests for the 0.2.0 fixes: trigger reset mode, Bool Equals/NotEquals,
    /// Object parameters in SetParameterAction, and transitions with a missing target.
    /// </summary>
    public sealed class PackageFixesTests
    {
        private readonly List<Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in _created)
            {
                if (obj != null)
                    Object.DestroyImmediate(obj);
            }
            _created.Clear();
        }

        private BehaviourGraph CreateEmptyGraph()
        {
            var g = ScriptableObject.CreateInstance<BehaviourGraph>();
            g.name = "TestGraph";
            g.EnsureRootMachine();
            _created.Add(g);
            return g;
        }

        private static TransitionData BoolTransition(string id, string targetId, string parameterName, ParameterComparison comparison, bool boolValue = true)
        {
            return new TransitionData
            {
                id = id,
                targetKind = TransitionTargetKind.State,
                targetId = targetId,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition
                    {
                        parameterName = parameterName,
                        parameterType = BlackboardParameterType.Bool,
                        comparison = comparison,
                        boolValue = boolValue
                    }
                }
            };
        }

        private static TransitionData TriggerTransition(string id, string targetId, string triggerName)
        {
            return new TransitionData
            {
                id = id,
                targetKind = TransitionTargetKind.State,
                targetId = targetId,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = triggerName, parameterType = BlackboardParameterType.Trigger }
                }
            };
        }

        /// <summary>
        /// Talking has no transition for RoutineChanged; Travel goes to Perform on it.
        /// The trigger is set during Talking, then the NPC returns to Travel.
        /// </summary>
        private BehaviourRuntimeInstance BuildLeftoverTriggerGraph(TriggerResetMode mode)
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            graph.parameters.Add(new BlackboardParameterDefinition { name = "RoutineChanged", type = BlackboardParameterType.Trigger, triggerResetMode = mode });
            graph.parameters.Add(new BlackboardParameterDefinition { name = "IsTalking", type = BlackboardParameterType.Bool, defaultBool = true });

            var talking = new BehaviourStateData { id = "talking", name = "Talking" };
            var travel = new BehaviourStateData { id = "travel", name = "Travel" };
            var perform = new BehaviourStateData { id = "perform", name = "Perform" };

            talking.transitions.Add(BoolTransition("t_talk_done", travel.id, "IsTalking", ParameterComparison.IsFalse));
            travel.transitions.Add(TriggerTransition("t_routine", perform.id, "RoutineChanged"));

            root.states.AddRange(new[] { talking, travel, perform });
            root.defaultStateId = talking.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            return runtime;
        }

        // ---------- Fix 1: trigger reset mode ----------

        [Test]
        public void TriggerResetMode_EndOfTick_LeftoverTriggerDoesNotFireInALaterState()
        {
            var runtime = BuildLeftoverTriggerGraph(TriggerResetMode.EndOfTick);
            Assert.AreEqual("Talking", runtime.ActiveStateName);

            runtime.Blackboard.SetTrigger("RoutineChanged");
            runtime.Tick(0.02f);

            Assert.AreEqual("Talking", runtime.ActiveStateName);
            Assert.IsFalse(runtime.Blackboard.GetTrigger("RoutineChanged"), "An EndOfTick trigger should be cleared after the Tick that evaluated it.");

            runtime.Blackboard.SetBool("IsTalking", false);
            runtime.Tick(0.02f);
            runtime.Tick(0.02f);

            Assert.AreEqual("Travel", runtime.ActiveStateName);
        }

        [Test]
        public void TriggerResetMode_WhenConsumed_KeepsAnimatorBehaviourByDefault()
        {
            Assert.AreEqual(TriggerResetMode.WhenConsumed, new BlackboardParameterDefinition().triggerResetMode);

            var runtime = BuildLeftoverTriggerGraph(TriggerResetMode.WhenConsumed);
            runtime.Blackboard.SetTrigger("RoutineChanged");
            runtime.Tick(0.02f);

            Assert.IsTrue(runtime.Blackboard.GetTrigger("RoutineChanged"));

            // Talking -> Travel, then the leftover trigger fires Travel -> Perform in the same Tick.
            runtime.Blackboard.SetBool("IsTalking", false);
            runtime.Tick(0.02f);

            Assert.AreEqual("Perform", runtime.ActiveStateName);
            Assert.IsFalse(runtime.Blackboard.GetTrigger("RoutineChanged"));
        }

        [Test]
        public void TriggerResetMode_EndOfTick_StillFiresWhenTheActiveStateUsesIt()
        {
            var runtime = BuildLeftoverTriggerGraph(TriggerResetMode.EndOfTick);
            runtime.Blackboard.SetBool("IsTalking", false);
            runtime.Tick(0.02f);
            Assert.AreEqual("Travel", runtime.ActiveStateName);

            runtime.Blackboard.SetTrigger("RoutineChanged");
            runtime.Tick(0.02f);

            Assert.AreEqual("Perform", runtime.ActiveStateName);
            Assert.IsFalse(runtime.Blackboard.GetTrigger("RoutineChanged"));
        }

        [Test]
        public void TriggerResetMode_TriggerSetByAnEnteredStateIsEvaluatedBeforeItIsCleared()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            graph.parameters.Add(new BlackboardParameterDefinition { name = "Go", type = BlackboardParameterType.Trigger, triggerResetMode = TriggerResetMode.EndOfTick });

            var a = new BehaviourStateData { id = "a", name = "A" };
            var b = new BehaviourStateData { id = "b", name = "B" };
            var c = new BehaviourStateData { id = "c", name = "C" };
            a.transitions.Add(new TransitionData { id = "t_ab", targetKind = TransitionTargetKind.State, targetId = b.id });
            b.actions.Add(new SetParameterAction { parameterName = "Go", parameterType = BlackboardParameterType.Trigger });
            b.transitions.Add(TriggerTransition("t_bc", c.id, "Go"));

            root.states.AddRange(new[] { a, b, c });
            root.defaultStateId = a.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            runtime.Tick(0.02f);

            Assert.AreEqual("C", runtime.ActiveStateName);
        }

        [Test]
        public void TriggerResetMode_GetTriggerResetModeReportsEachParameter()
        {
            var bb = new Blackboard(new[]
            {
                new BlackboardParameterDefinition { name = "Fast", type = BlackboardParameterType.Trigger, triggerResetMode = TriggerResetMode.EndOfTick },
                new BlackboardParameterDefinition { name = "Sticky", type = BlackboardParameterType.Trigger },
                new BlackboardParameterDefinition { name = "Flag", type = BlackboardParameterType.Bool, triggerResetMode = TriggerResetMode.EndOfTick }
            });

            Assert.AreEqual(TriggerResetMode.EndOfTick, bb.GetTriggerResetMode("Fast"));
            Assert.AreEqual(TriggerResetMode.WhenConsumed, bb.GetTriggerResetMode("Sticky"));
            Assert.AreEqual(TriggerResetMode.WhenConsumed, bb.GetTriggerResetMode("Flag"), "Non-trigger parameters ignore the reset mode.");
            Assert.AreEqual(TriggerResetMode.WhenConsumed, bb.GetTriggerResetMode("Missing"));

            bb.SetBool("Flag", true);
            bb.SetTrigger("Fast");
            bb.SetTrigger("Sticky");
            bb.ClearEndOfTickTriggers();

            Assert.IsFalse(bb.GetTrigger("Fast"));
            Assert.IsTrue(bb.GetTrigger("Sticky"));
            Assert.IsTrue(bb.GetBool("Flag"));
        }

        [Test]
        public void TriggerResetMode_SetThroughEditorOperationsAndCloned()
        {
            var graph = CreateEmptyGraph();
            BehaviourGraphOperations.AddParameter(graph, "RoutineChanged", BlackboardParameterType.Trigger, "EndOfTick");
            Assert.AreEqual(TriggerResetMode.EndOfTick, graph.FindParameter("RoutineChanged").triggerResetMode);

            BehaviourGraphOperations.SetParameterDefault(graph, "RoutineChanged", TriggerResetMode.WhenConsumed);
            Assert.AreEqual(TriggerResetMode.WhenConsumed, graph.FindParameter("RoutineChanged").triggerResetMode);

            BehaviourGraphOperations.SetParameterDefault(graph, "RoutineChanged", true);
            var def = graph.FindParameter("RoutineChanged");
            Assert.AreEqual(TriggerResetMode.EndOfTick, def.triggerResetMode);
            Assert.AreEqual(TriggerResetMode.EndOfTick, def.Clone().triggerResetMode);
        }

        // ---------- Fix 2: Bool Equals / NotEquals ----------

        [TestCase(false, ParameterComparison.Equals, false, true)]
        [TestCase(true, ParameterComparison.Equals, false, false)]
        [TestCase(true, ParameterComparison.Equals, true, true)]
        [TestCase(false, ParameterComparison.Equals, true, false)]
        [TestCase(false, ParameterComparison.NotEquals, false, false)]
        [TestCase(true, ParameterComparison.NotEquals, false, true)]
        [TestCase(true, ParameterComparison.NotEquals, true, false)]
        [TestCase(false, ParameterComparison.NotEquals, true, true)]
        public void BoolCondition_EqualsAndNotEqualsCompareAgainstBoolValue(bool parameterValue, ParameterComparison comparison, bool boolValue, bool expected)
        {
            var bb = new Blackboard(new[]
            {
                new BlackboardParameterDefinition { name = "Flag", type = BlackboardParameterType.Bool, defaultBool = parameterValue }
            });
            var ctx = new BehaviourContext(null, null, bb);
            var condition = new ParameterCondition
            {
                parameterName = "Flag",
                parameterType = BlackboardParameterType.Bool,
                comparison = comparison,
                boolValue = boolValue
            };

            Assert.AreEqual(expected, condition.Evaluate(ctx));
        }

        [Test]
        public void BoolCondition_DefaultBoolValueKeepsOldEqualsMeaningAndSummaryShowsValue()
        {
            var condition = new ParameterCondition { parameterName = "Flag", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.Equals };
            Assert.IsTrue(condition.boolValue, "Equals without a value used to mean IsTrue; the default keeps that.");
            Assert.AreEqual("Flag == true", condition.GetSummary());

            condition.boolValue = false;
            Assert.AreEqual("Flag == false", condition.GetSummary());

            condition.comparison = ParameterComparison.IsFalse;
            Assert.AreEqual("Flag is false", condition.GetSummary());
        }

        [Test]
        public void BoolCondition_EqualsFalseDrivesATransition()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            graph.parameters.Add(new BlackboardParameterDefinition { name = "HasSpot", type = BlackboardParameterType.Bool, defaultBool = true });

            var work = new BehaviourStateData { id = "work", name = "Work" };
            var wander = new BehaviourStateData { id = "wander", name = "Wander" };
            work.transitions.Add(BoolTransition("t_lost", wander.id, "HasSpot", ParameterComparison.Equals, boolValue: false));
            root.states.AddRange(new[] { work, wander });
            root.defaultStateId = work.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            runtime.Tick(0.02f);
            Assert.AreEqual("Work", runtime.ActiveStateName);

            runtime.Blackboard.SetBool("HasSpot", false);
            runtime.Tick(0.02f);
            Assert.AreEqual("Wander", runtime.ActiveStateName);
        }

        // ---------- Fix 3: Object parameters in SetParameterAction ----------

        [Test]
        public void SetParameterAction_SetsObjectParameterOnEnterAndOnExit()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            graph.parameters.Add(new BlackboardParameterDefinition { name = "CurrentActivity", type = BlackboardParameterType.Object });
            graph.parameters.Add(new BlackboardParameterDefinition { name = "Leave", type = BlackboardParameterType.Bool });

            var activity = ScriptableObject.CreateInstance<BehaviourGraph>();
            activity.name = "ForgeActivity";
            _created.Add(activity);

            var perform = new BehaviourStateData { id = "perform", name = "Perform" };
            perform.actions.Add(new SetParameterAction
            {
                phase = SetParameterAction.ExecutionPhase.OnEnter,
                parameterName = "CurrentActivity",
                parameterType = BlackboardParameterType.Object,
                objectValue = activity
            });
            perform.actions.Add(new SetParameterAction
            {
                phase = SetParameterAction.ExecutionPhase.OnExit,
                parameterName = "CurrentActivity",
                parameterType = BlackboardParameterType.Object,
                objectValue = null
            });
            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            perform.transitions.Add(BoolTransition("t_leave", idle.id, "Leave", ParameterComparison.IsTrue));

            root.states.AddRange(new[] { perform, idle });
            root.defaultStateId = perform.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            Assert.AreSame(activity, runtime.Blackboard.GetObject("CurrentActivity"));

            runtime.Blackboard.SetBool("Leave", true);
            runtime.Tick(0.02f);
            Assert.AreEqual("Idle", runtime.ActiveStateName);
            Assert.IsNull(runtime.Blackboard.GetObject("CurrentActivity"));
        }

        [Test]
        public void SetParameterAction_ObjectSummaryNamesTheObject()
        {
            var activity = ScriptableObject.CreateInstance<BehaviourGraph>();
            activity.name = "ForgeActivity";
            _created.Add(activity);

            var action = new SetParameterAction { parameterName = "CurrentActivity", parameterType = BlackboardParameterType.Object, objectValue = activity };
            Assert.AreEqual("CurrentActivity = ForgeActivity", action.GetSummary());

            action.objectValue = null;
            Assert.AreEqual("CurrentActivity = null", action.GetSummary());
        }

        // ---------- Fix 4: transitions with a missing target ----------

        [Test]
        public void MissingTargetState_TransitionIsSkippedAndNpcKeepsItsState()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            var walk = new BehaviourStateData { id = "walk", name = "Walk" };
            idle.transitions.Add(new TransitionData { id = "t_ghost", targetKind = TransitionTargetKind.State, targetId = "deleted_state" });
            idle.transitions.Add(new TransitionData { id = "t_walk", targetKind = TransitionTargetKind.State, targetId = walk.id });
            root.states.AddRange(new[] { idle, walk });
            root.defaultStateId = idle.id;

            LogAssert.Expect(LogType.Warning, new Regex("t_ghost.*missing State 'deleted_state'"));
            var runtime = new BehaviourRuntimeInstance(graph);
            CollectionAssert.AreEqual(new[] { "t_ghost" }, runtime.TransitionsWithMissingTarget);

            runtime.Start();
            runtime.Tick(0.02f);

            // The broken higher-priority transition is skipped; the next valid one fires.
            Assert.AreEqual("Walk", runtime.ActiveStateName);
        }

        [Test]
        public void MissingTargetState_AnyStateAndEntryTransitionsAreSkipped()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            root.states.Add(idle);
            root.defaultStateId = idle.id;
            root.entryTransitions.Add(new TransitionData { id = "t_entry_ghost", targetKind = TransitionTargetKind.State, targetId = "gone" });
            root.anyStateTransitions.Add(new TransitionData { id = "t_any_ghost", targetKind = TransitionTargetKind.SubStateMachine, targetId = "gone_machine" });

            LogAssert.Expect(LogType.Warning, new Regex("t_entry_ghost"));
            LogAssert.Expect(LogType.Warning, new Regex("t_any_ghost"));
            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            Assert.AreEqual("Idle", runtime.ActiveStateName, "Entry falls back to the default state.");

            runtime.Tick(0.02f);
            runtime.Tick(0.02f);
            Assert.AreEqual("Idle", runtime.ActiveStateName);
            CollectionAssert.AreEquivalent(new[] { "t_entry_ghost", "t_any_ghost" }, runtime.TransitionsWithMissingTarget);
        }

        [Test]
        public void TransitionIntoEmptySubMachine_FallsBackToRootEntry()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            graph.parameters.Add(new BlackboardParameterDefinition { name = "Go", type = BlackboardParameterType.Bool });

            var empty = new StateMachineData { id = "empty", name = "Empty", parentMachineId = root.id };
            graph.stateMachines.Add(empty);
            root.subStateMachines.Add(new SubStateMachineRef { id = "ref_empty", targetMachineId = empty.id });

            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            var work = new BehaviourStateData { id = "work", name = "Work" };
            work.transitions.Add(BoolTransition("t_into_empty", empty.id, "Go", ParameterComparison.IsTrue));
            work.transitions[0].targetKind = TransitionTargetKind.SubStateMachine;
            idle.transitions.Add(new TransitionData { id = "t_work", targetKind = TransitionTargetKind.State, targetId = work.id, minStateTime = 1f });
            root.states.AddRange(new[] { idle, work });
            root.defaultStateId = idle.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            runtime.Tick(1.5f);
            Assert.AreEqual("Work", runtime.ActiveStateName);

            LogAssert.Expect(LogType.Warning, new Regex("t_into_empty.*left no active state"));
            runtime.Blackboard.SetBool("Go", true);
            runtime.Tick(0.02f);

            Assert.AreEqual("Idle", runtime.ActiveStateName, "The NPC must never be left without an active state.");
            Assert.IsTrue(runtime.IsRunning);
        }

        [Test]
        public void MissingTargetState_ValidationReportsItAsAnError()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            idle.transitions.Add(new TransitionData { id = "t_ghost", targetKind = TransitionTargetKind.State, targetId = "deleted_state" });
            root.states.Add(idle);
            root.defaultStateId = idle.id;

            var issues = BehaviourGraphOperations.ValidateGraph(graph);

            Assert.IsTrue(
                issues.Exists(i => i.TransitionId == "t_ghost" && i.Severity == GraphValidationSeverity.Error),
                string.Join("\n", issues.ConvertAll(i => i.Message)));
        }
    }
}
