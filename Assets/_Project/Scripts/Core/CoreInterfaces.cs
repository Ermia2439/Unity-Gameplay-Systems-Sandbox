using UnityEngine;

namespace Sandbox.Core
{
    public interface IDamageable
    {
        float CurrentHealth { get; }
        float MaxHealth { get; }
        bool IsAlive { get; }
        void TakeDamage(float amount);
        void Heal(float amount);
    }

    public interface IInteractable
    {
        string InteractionPrompt { get; }
        void Interact(GameObject interactor);
    }

    public interface IState
    {
        void Enter();
        void Tick(float deltaTime);
        void Exit();
    }

    public interface ISaveable
    {
        string SaveKey { get; }
        string CaptureStateJson();
        void RestoreStateJson(string json);
    }
}
