using System.Collections.Generic;
using BehaviourFSM.Editor;
using NUnit.Framework;
using UnityEngine;

namespace BehaviourFSM.Tests
{
    public sealed class BehaviourFsmTests
    {
        private sealed class RecordingAction : StateAction
        {
            public readonly List<string> Events;
            public readonly string Tag;
            public int UpdateCount;
            public int FixedUpdateCount;
            public bool CompleteOnEnter;

            public RecordingAction(List<string> events, string tag, bool completeOnEnter = false)
            {
                Events = events;
                Tag = tag;
                CompleteOnEnter = completeOnEnter;
            }

            public override void OnEnter(BehaviourContext ctx)
            {
                Events.Add($"Enter:{Tag}");
                if (CompleteOnEnter)
                    MarkComplete();
            }

            public override void OnUpdate(BehaviourContext ctx, float deltaTime)
            {
                UpdateCount++;
            }

            public override void OnFixedUpdate(BehaviourContext ctx, float fixedDeltaTime)
            {
                FixedUpdateCount++;
            }

            public override void OnExit(BehaviourContext ctx)
            {
                Events.Add($"Exit:{Tag}");
            }
        }

        private sealed class ParameterlessRecordingAction : StateAction
        {
            public string tag = "A";
            public int enterCount;
            public int exitCount;

            public override void OnEnter(BehaviourContext ctx) => enterCount++;
            public override void OnExit(BehaviourContext ctx) => exitCount++;
        }

        private BehaviourGraph CreateEmptyGraph()
        {
            var g = ScriptableObject.CreateInstance<BehaviourGraph>();
            g.EnsureRootMachine();
            return g;
        }

        [Test]
        public void EntryAndDefaultState_LifecycleOrderAndTicksWork()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            var log = new List<string>();

            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            idle.actions.Add(new RecordingAction(log, "Idle"));
            root.states.Add(idle);
            root.defaultStateId = idle.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();

            Assert.AreEqual("Idle", runtime.ActiveStateName);
            CollectionAssert.AreEqual(new[] { "Enter:Idle" }, log);

            runtime.Tick(0.1f);
            runtime.FixedTick(0.02f);

            var activeAction = (RecordingAction)runtime.GetActiveRuntimeActions()[0];
            Assert.AreEqual(1, activeAction.UpdateCount);
            Assert.AreEqual(1, activeAction.FixedUpdateCount);
            Assert.AreEqual(0.1f, runtime.StateElapsedTime, 0.0001f);

            runtime.Stop();
            CollectionAssert.AreEqual(new[] { "Enter:Idle", "Exit:Idle" }, log);
            Object.DestroyImmediate(graph);
        }

        [Test]
        public void TransitionPriority_FirstMatchingTransitionWins()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            graph.parameters.Add(new BlackboardParameterDefinition { name = "GoA", type = BlackboardParameterType.Bool, defaultBool = true });
            graph.parameters.Add(new BlackboardParameterDefinition { name = "GoB", type = BlackboardParameterType.Bool, defaultBool = true });

            var sStart = new BehaviourStateData { id = "start", name = "Start" };
            var sHigh = new BehaviourStateData { id = "high", name = "HighPriority" };
            var sLow = new BehaviourStateData { id = "low", name = "LowPriority" };

            sStart.transitions.Add(new TransitionData
            {
                id = "t1",
                targetKind = TransitionTargetKind.State,
                targetId = sHigh.id,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = "GoA", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.IsTrue }
                }
            });
            sStart.transitions.Add(new TransitionData
            {
                id = "t2",
                targetKind = TransitionTargetKind.State,
                targetId = sLow.id,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = "GoB", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.IsTrue }
                }
            });

            root.states.AddRange(new[] { sStart, sHigh, sLow });
            root.defaultStateId = sStart.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            runtime.Tick(0.016f);

            Assert.AreEqual("HighPriority", runtime.ActiveStateName);
            Object.DestroyImmediate(graph);
        }

        [Test]
        public void AnyState_RespectsCanTransitionToSelf()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            graph.parameters.Add(new BlackboardParameterDefinition { name = "Alert", type = BlackboardParameterType.Bool, defaultBool = true });

            var sAlert = new BehaviourStateData { id = "alert", name = "Alert" };
            var act = new ParameterlessRecordingAction();
            sAlert.actions.Add(act);
            root.states.Add(sAlert);
            root.defaultStateId = sAlert.id;

            var anyTrans = new TransitionData
            {
                id = "any_alert",
                targetKind = TransitionTargetKind.State,
                targetId = sAlert.id,
                canTransitionToSelf = false,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = "Alert", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.IsTrue }
                }
            };
            root.anyStateTransitions.Add(anyTrans);

            var rtNoSelf = new BehaviourRuntimeInstance(graph);
            rtNoSelf.Start();
            rtNoSelf.Tick(0.02f);
            var rtAct1 = (ParameterlessRecordingAction)rtNoSelf.GetActiveRuntimeActions()[0];
            Assert.AreEqual(1, rtAct1.enterCount);
            Assert.AreEqual(0, rtAct1.exitCount);

            anyTrans.canTransitionToSelf = true;
            var rtWithSelf = new BehaviourRuntimeInstance(graph);
            rtWithSelf.Start();
            rtWithSelf.Tick(0.02f);
            var rtAct2 = (ParameterlessRecordingAction)rtWithSelf.GetActiveRuntimeActions()[0];
            Assert.AreEqual(2, rtAct2.enterCount);
            Assert.AreEqual(1, rtAct2.exitCount);

            Object.DestroyImmediate(graph);
        }

        [Test]
        public void TriggerCondition_ConsumedOnlyWhenAllConditionsPass()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            graph.parameters.Add(new BlackboardParameterDefinition { name = "Attack", type = BlackboardParameterType.Trigger });
            graph.parameters.Add(new BlackboardParameterDefinition { name = "HasWeapon", type = BlackboardParameterType.Bool, defaultBool = false });

            var idle = new BehaviourStateData { id = "idle", name = "Idle" };
            var attack = new BehaviourStateData { id = "attack", name = "Attack" };

            idle.transitions.Add(new TransitionData
            {
                id = "t_attack",
                targetKind = TransitionTargetKind.State,
                targetId = attack.id,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = "Attack", parameterType = BlackboardParameterType.Trigger },
                    new ParameterCondition { parameterName = "HasWeapon", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.IsTrue }
                }
            });

            root.states.AddRange(new[] { idle, attack });
            root.defaultStateId = idle.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();

            runtime.Blackboard.SetTrigger("Attack");
            runtime.Tick(0.02f);

            // Blocked by HasWeapon == false -> trigger MUST remain active
            Assert.AreEqual("Idle", runtime.ActiveStateName);
            Assert.IsTrue(runtime.Blackboard.GetTrigger("Attack"));

            // Now satisfy HasWeapon -> transition fires and consumes Trigger
            runtime.Blackboard.SetBool("HasWeapon", true);
            runtime.Tick(0.02f);

            Assert.AreEqual("Attack", runtime.ActiveStateName);
            Assert.IsFalse(runtime.Blackboard.GetTrigger("Attack"));
            Object.DestroyImmediate(graph);
        }

        [Test]
        public void WaitForStateCompletion_WaitsUntilWaitActionFinishes()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            var sWait = new BehaviourStateData { id = "wait", name = "WaitState" };
            sWait.actions.Add(new WaitAction { duration = 0.5f });
            var sDone = new BehaviourStateData { id = "done", name = "DoneState" };

            sWait.transitions.Add(new TransitionData
            {
                id = "t_done",
                targetKind = TransitionTargetKind.State,
                targetId = sDone.id,
                waitForStateCompletion = true
            });

            root.states.AddRange(new[] { sWait, sDone });
            root.defaultStateId = sWait.id;

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();

            runtime.Tick(0.3f);
            Assert.AreEqual("WaitState", runtime.ActiveStateName);

            runtime.Tick(0.25f);
            Assert.AreEqual("DoneState", runtime.ActiveStateName);
            Object.DestroyImmediate(graph);
        }

        [Test]
        public void SubStateMachine_EntersChildAndExitsThroughParentExitTransition()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            graph.parameters.Add(new BlackboardParameterDefinition { name = "Engage", type = BlackboardParameterType.Bool, defaultBool = true });
            graph.parameters.Add(new BlackboardParameterDefinition { name = "EnemyDead", type = BlackboardParameterType.Bool, defaultBool = false });

            var sPatrol = new BehaviourStateData { id = "patrol", name = "Patrol" };
            var sVictory = new BehaviourStateData { id = "victory", name = "Victory" };

            var combatMachine = new StateMachineData
            {
                id = "combat",
                name = "Combat",
                parentMachineId = root.id
            };
            var sChase = new BehaviourStateData { id = "chase", name = "Chase" };
            combatMachine.states.Add(sChase);
            combatMachine.defaultStateId = sChase.id;

            sChase.transitions.Add(new TransitionData
            {
                id = "t_exit_combat",
                targetKind = TransitionTargetKind.Exit,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = "EnemyDead", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.IsTrue }
                }
            });

            var combatRef = new SubStateMachineRef
            {
                id = "ref_combat",
                targetMachineId = combatMachine.id,
                exitTransitions = new List<TransitionData>
                {
                    new TransitionData
                    {
                        id = "t_to_victory",
                        targetKind = TransitionTargetKind.State,
                        targetId = sVictory.id
                    }
                }
            };

            sPatrol.transitions.Add(new TransitionData
            {
                id = "t_to_combat",
                targetKind = TransitionTargetKind.SubStateMachine,
                targetId = combatMachine.id,
                conditions = new List<TransitionCondition>
                {
                    new ParameterCondition { parameterName = "Engage", parameterType = BlackboardParameterType.Bool, comparison = ParameterComparison.IsTrue }
                }
            });

            root.states.AddRange(new[] { sPatrol, sVictory });
            root.subStateMachines.Add(combatRef);
            root.defaultStateId = sPatrol.id;
            graph.stateMachines.Add(combatMachine);

            var runtime = new BehaviourRuntimeInstance(graph);
            runtime.Start();
            Assert.AreEqual("Patrol", runtime.ActiveStateName);

            runtime.Tick(0.02f);
            Assert.AreEqual("Chase", runtime.ActiveStateName);
            Assert.AreEqual("Root > Combat > Chase", runtime.GetActiveBreadcrumb());

            runtime.Blackboard.SetBool("EnemyDead", true);
            runtime.Tick(0.02f);
            Assert.AreEqual("Victory", runtime.ActiveStateName);
            Object.DestroyImmediate(graph);
        }

        [Test]
        public void SharedGraphAsset_IsolatesTwoNpcInstances()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();
            graph.parameters.Add(new BlackboardParameterDefinition { name = "Speed", type = BlackboardParameterType.Float, defaultFloat = 3f });

            var sWait = new BehaviourStateData { id = "wait", name = "Wait" };
            sWait.actions.Add(new WaitAction { duration = 1f });
            var sNext = new BehaviourStateData { id = "next", name = "Next" };
            sWait.transitions.Add(new TransitionData { id = "t1", targetKind = TransitionTargetKind.State, targetId = sNext.id, waitForStateCompletion = true });

            root.states.AddRange(new[] { sWait, sNext });
            root.defaultStateId = sWait.id;

            var npcA = new BehaviourRuntimeInstance(graph, overrides: new[]
            {
                new BlackboardOverride { parameterName = "Speed", type = BlackboardParameterType.Float, floatValue = 10f }
            });
            var npcB = new BehaviourRuntimeInstance(graph);

            npcA.Start();
            npcB.Start();

            Assert.AreEqual(10f, npcA.Blackboard.GetFloat("Speed"));
            Assert.AreEqual(3f, npcB.Blackboard.GetFloat("Speed"));

            npcA.Tick(1.1f);
            npcB.Tick(0.2f);

            Assert.AreEqual("Next", npcA.ActiveStateName);
            Assert.AreEqual("Wait", npcB.ActiveStateName);
            Object.DestroyImmediate(graph);
        }

        [Test]
        public void EditorOperations_BuildValidateAndAutoLayoutGraphCleanly()
        {
            var graph = CreateEmptyGraph();
            var root = graph.GetRootMachine();

            BehaviourGraphOperations.AddParameter(graph, "SeeTarget", BlackboardParameterType.Bool, false);
            var idle = BehaviourGraphOperations.AddState(graph, root.id, "Idle", setAsDefault: true);
            var combat = BehaviourGraphOperations.AddSubStateMachine(graph, root.id, "Combat");
            var attack = BehaviourGraphOperations.AddState(graph, combat.id, "Attack", setAsDefault: true);

            BehaviourGraphOperations.AddAction(graph, combat.id, attack.id, typeof(WaitAction),
                new Dictionary<string, object> { { "duration", 2.0f } });

            var tEnterCombat = BehaviourGraphOperations.AddTransition(
                graph, root.id, TransitionSourceKind.State, idle.id,
                TransitionTargetKind.SubStateMachine, combat.id);

            BehaviourGraphOperations.AddCondition(graph, tEnterCombat.id, typeof(ParameterCondition),
                new Dictionary<string, object>
                {
                    { "parameterName", "SeeTarget" },
                    { "parameterType", BlackboardParameterType.Bool },
                    { "comparison", ParameterComparison.IsTrue }
                });

            BehaviourGraphOperations.AddTransition(
                graph, combat.id, TransitionSourceKind.State, attack.id,
                TransitionTargetKind.Exit, string.Empty, waitForStateCompletion: true);

            BehaviourGraphOperations.AutoLayoutAll(graph);
            var issues = BehaviourGraphOperations.ValidateGraph(graph);

            Assert.AreEqual(0, issues.Count, string.Join("\n", issues.ConvertAll(i => i.Message)));
            Object.DestroyImmediate(graph);
        }
    }
}
