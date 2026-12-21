using System;
using UnityEngine;

namespace BehaviourFSM
{
    [Serializable]
    [BehaviourCategory("Debug", DisplayName = "Debug Log", Description = "Logs a message to the Unity console on enter or exit.")]
    public class DebugLogAction : StateAction
    {
        public enum LogPhase
        {
            OnEnter = 0,
            OnExit = 1
        }

        public string message = "Entered state";
        public LogPhase phase = LogPhase.OnEnter;
        public bool completeImmediately = true;

        public override void OnEnter(BehaviourContext ctx)
        {
            if (phase == LogPhase.OnEnter)
                EmitLog(ctx);

            if (completeImmediately)
                MarkComplete();
        }

        public override void OnExit(BehaviourContext ctx)
        {
            if (phase == LogPhase.OnExit)
                EmitLog(ctx);
        }

        private void EmitLog(BehaviourContext ctx)
        {
            string owner = ctx?.GameObject != null ? ctx.GameObject.name : "BehaviourRuntime";
            Debug.Log($"[{owner} :: {ctx?.ActiveStateName}] {message}", ctx?.GameObject);
        }

        public override string GetSummary() => $"Log \"{message}\"";
    }
}
