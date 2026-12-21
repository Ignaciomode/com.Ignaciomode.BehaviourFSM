using System.Collections.Generic;
using UnityEngine;

namespace BehaviourFSM
{
    /// <summary>
    /// MonoBehaviour component placed on an NPC GameObject to run a <see cref="BehaviourGraph"/>
    /// (analogous to Unity's Animator component).
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Behaviour FSM/Behaviour Machine Runner")]
    public class BehaviourMachineRunner : MonoBehaviour
    {
        [SerializeField] private BehaviourGraph graph;
        [SerializeField] private bool initializeOnStart = true;
        [SerializeField] private List<BlackboardOverride> parameterOverrides = new();

        public BehaviourGraph Graph => graph;
        public BehaviourRuntimeInstance Runtime { get; private set; }
        public Blackboard Blackboard => Runtime?.Blackboard;
        public bool IsRunning => Runtime != null && Runtime.IsRunning;
        public List<BlackboardOverride> ParameterOverrides => parameterOverrides;

        private void Start()
        {
            if (initializeOnStart && graph != null)
                InitializeAndStart();
        }

        private void Update()
        {
            if (Runtime != null && Runtime.IsRunning)
                Runtime.Tick(Time.deltaTime);
        }

        private void FixedUpdate()
        {
            if (Runtime != null && Runtime.IsRunning)
                Runtime.FixedTick(Time.fixedDeltaTime);
        }

        private void OnDestroy()
        {
            Runtime?.Stop();
        }

        public void SetGraph(BehaviourGraph newGraph, bool startImmediately = false)
        {
            Runtime?.Stop();
            Runtime = null;
            graph = newGraph;

            if (startImmediately && graph != null)
                InitializeAndStart();
        }

        public void InitializeAndStart()
        {
            if (graph == null)
            {
                Debug.LogWarning($"[BehaviourFSM] BehaviourMachineRunner on '{name}' has no BehaviourGraph assigned.", this);
                return;
            }

            Runtime?.Stop();
            Runtime = new BehaviourRuntimeInstance(graph, this, gameObject, parameterOverrides);
            Runtime.Start();
        }

        public void StopMachine()
        {
            Runtime?.Stop();
        }

        public bool GetBool(string parameterName) => Blackboard != null && Blackboard.GetBool(parameterName);
        public void SetBool(string parameterName, bool value) => Blackboard?.SetBool(parameterName, value);

        public int GetInt(string parameterName) => Blackboard != null ? Blackboard.GetInt(parameterName) : 0;
        public void SetInt(string parameterName, int value) => Blackboard?.SetInt(parameterName, value);

        public float GetFloat(string parameterName) => Blackboard != null ? Blackboard.GetFloat(parameterName) : 0f;
        public void SetFloat(string parameterName, float value) => Blackboard?.SetFloat(parameterName, value);

        public void SetTrigger(string parameterName) => Blackboard?.SetTrigger(parameterName);
        public void ResetTrigger(string parameterName) => Blackboard?.ResetTrigger(parameterName);

        public string GetString(string parameterName) => Blackboard != null ? Blackboard.GetString(parameterName) : string.Empty;
        public void SetString(string parameterName, string value) => Blackboard?.SetString(parameterName, value);

        public Vector3 GetVector3(string parameterName) => Blackboard != null ? Blackboard.GetVector3(parameterName) : Vector3.zero;
        public void SetVector3(string parameterName, Vector3 value) => Blackboard?.SetVector3(parameterName, value);

        public UnityEngine.Object GetObject(string parameterName) => Blackboard?.GetObject(parameterName);
        public T GetObject<T>(string parameterName) where T : UnityEngine.Object => Blackboard?.GetObject<T>(parameterName);
        public void SetObject(string parameterName, UnityEngine.Object value) => Blackboard?.SetObject(parameterName, value);

        public bool ForceState(string stateIdOrName) => Runtime != null && Runtime.ForceState(stateIdOrName);
    }
}
