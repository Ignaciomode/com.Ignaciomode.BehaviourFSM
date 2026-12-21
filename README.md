# Behaviour FSM (`com.ignaciomode.behaviourfsm`)

An Animator-style visual behaviour state machine for Unity 6+ NPC AI, with typed Blackboard parameters, Sub-State Machines, embedded `[SerializeReference]` Actions & Conditions, Play Mode live debugging, and optional zero-config Unity MCP integration.

## Features

- **Animator-style visual editor** (`Window > AI > Behaviour FSM Editor`, or double-click any `BehaviourGraph` asset): portless state nodes, bidirectional offset chevron arrows, `Entry` / `Any State` / `Exit` / `(Up) Parent` nodes, breadcrumbs for nested Sub-State Machines, embedded Inspector, undo/redo, and BFS auto-layout.
- **Shared asset, isolated per-NPC runtime**: `BehaviourGraph` is a `ScriptableObject` asset with flat Sub-State Machine storage (no Unity serialization depth warnings). Each `BehaviourMachineRunner` clones its own runtime action/condition instances and Blackboard.
- **Typed Blackboard**: `Bool`, `Int`, `Float`, `Trigger`, `String`, `Vector3`, and `Object`, with per-NPC overrides on `BehaviourMachineRunner` and change-detection guards on `OnParameterChanged`.
- **Execution semantics**: `Entry` transitions → default state fallback, `Any State` transitions (respecting `canTransitionToSelf`), transition priority ordering, `waitForStateCompletion` (*Has Exit Time* equivalent), `minStateTime`, and trigger consumption only when all conditions pass.
- **Trigger reset modes**: each Trigger parameter has a **Reset** option. `WhenConsumed` (default) keeps Animator behaviour: the trigger stays set until a transition that checks it fires. `EndOfTick` clears the trigger at the end of the first `Tick` that evaluates it, used or not, so a trigger set while the NPC is in an unrelated state can't fire later.
- **Broken transitions are never taken**: a transition whose target state or sub-state machine no longer exists is skipped at runtime (with a warning) and reported as an error by **Validate Graph**, so an NPC is never left without an active state.
- **Starter pack**: `WaitAction`, `DebugLogAction`, `SetParameterAction`, `ParameterCondition`, and `StateElapsedTimeCondition`.
- **Play Mode live debugging**: select any GameObject with `BehaviourMachineRunner` to highlight active states (with progress bar), flash fired transitions, and tweak parameters/triggers live.
- **Optional Unity MCP tool (`manage_behaviour_fsm`)**: `BehaviourFSM.Editor.MCP` uses `versionDefines` + `defineConstraints` on `com.coplaydev.unity-mcp`, so it auto-activates when Unity MCP is installed and adds zero dependencies when it isn't.

## Installation

Add via Unity Package Manager (**Window → Package Manager → + → Add package from git URL…**):

```
https://github.com/Ignaciomode/com.Ignaciomode.BehaviourFSM.git
```

Or add to `Packages/manifest.json`:

```json
"com.ignaciomode.behaviourfsm": "https://github.com/Ignaciomode/com.Ignaciomode.BehaviourFSM.git"
```

To expose the package's EditMode tests in Unity's Test Runner, add `"com.ignaciomode.behaviourfsm"` to `"testables"` in `Packages/manifest.json`.

## Quick Start

1. Right-click in the Project window → **Create → Behaviour FSM → Behaviour Graph**.
2. Double-click the asset to open the **Behaviour FSM Editor**.
3. Click **`+`** in **Parameters** to add Blackboard parameters (`Bool`, `Int`, `Float`, `Trigger`, `String`, `Vector3`, `Object`).
4. Right-click the canvas → **Create State** (or **Create Sub-State Machine**), then add actions in the right Inspector via **`+ Add Action`**.
5. Right-click a node → **Make Transition** → click a target node, then click the arrow to configure conditions and `Wait For State Completion`.
6. Attach **Behaviour Machine Runner** (`Add Component → Behaviour FSM → Behaviour Machine Runner`) to your NPC and assign the graph.
7. Drive parameters from code:
   ```csharp
   runner.SetBool("CanSeePlayer", true);
   runner.SetTrigger("Attack");
   runner.SetObject("Target", targetTransform);
   ```

## Writing Custom Actions & Conditions

Any `[Serializable]` subclass of `StateAction` or `TransitionCondition` is auto-discovered in both the visual type picker and MCP `list_types`:

```csharp
using System;
using BehaviourFSM;

[Serializable]
[BehaviourCategory("Movement", DisplayName = "Patrol Area")]
public class PatrolAreaAction : StateAction
{
    public float moveSpeed = 3.2f;

    public override void OnEnter(BehaviourContext ctx)
    {
        // Initialize per-NPC state here (ctx.GetCachedComponent<T>() avoids repeated GetComponent calls)
    }

    public override void OnUpdate(BehaviourContext ctx, float deltaTime)
    {
        // Call MarkComplete() when done to unlock "Wait For State Completion" transitions
    }
}
```

## Optional Unity MCP Integration

When `com.coplaydev.unity-mcp` is installed, the **`manage_behaviour_fsm`** tool is registered automatically:

- **Discovery & read**: `list_graphs`, `list_types`, `get_graph`, `validate_graph`
- **Authoring & layout**: `graph_create`, `graph_add_parameter`, `graph_remove_parameter`, `graph_set_parameter_default`, `graph_add_state`, `graph_remove_state`, `graph_set_default_state`, `graph_add_sub_state_machine`, `graph_remove_sub_state_machine`, `graph_add_action`, `graph_update_action`, `graph_remove_action`, `graph_add_transition`, `graph_update_transition`, `graph_remove_transition`, `graph_reorder_transition`, `graph_add_condition`, `graph_update_condition`, `graph_remove_condition`, `graph_auto_layout`, `graph_open_window`
- **Scene & runtime**: `runner_assign`, `runner_get_state`, `runner_set_parameter`, `runner_force_state`

## Requirements

- Unity `6000.0` or newer (tested on `6000.3.27f2`).
- Zero required external package dependencies.
