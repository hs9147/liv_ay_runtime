// S5 — Physics dice roll with RNG-determined face correction.
//
// Usage:
//   diceRoller.Roll(targetFace, onLanded);
//
// The die spins freely (no gravity, angular drag slows it) then snaps to
// the caller-supplied face and fires onLanded(face).  The caller is
// responsible for passing the Engine's RNG result as targetFace (1-6).
//
// No floor collider is needed — the die floats in place and only rotates.

using System;
using UnityEngine;

namespace Livay.Runtime.Presentation
{
    public class DiceRoller : MonoBehaviour
    {
        [Tooltip("Impulse magnitude applied to Rigidbody.angularVelocity at roll start.")]
        public float SpinImpulse = 12f;

        [Tooltip("Angular velocity threshold below which the die is considered settled.")]
        public float SettleThreshold = 0.15f;

        [Tooltip("Minimum seconds before settle check begins (ensures visible spin).")]
        public float MinSpinTime = 0.4f;

        // Local rotations that put each face (1–6) pointing world-up.
        // Layout follows standard die convention (opposite faces sum to 7).
        static readonly Quaternion[] FaceUp = new Quaternion[]
        {
            Quaternion.identity,                    // [0] unused
            Quaternion.identity,                    // 1: +Y local up
            Quaternion.Euler(90f,  0f,  0f),        // 2: +Z local → world up
            Quaternion.Euler( 0f,  0f, 90f),        // 3: +X local → world up
            Quaternion.Euler( 0f,  0f,-90f),        // 4: -X local → world up
            Quaternion.Euler(-90f, 0f,  0f),        // 5: -Z local → world up
            Quaternion.Euler(180f, 0f,  0f),        // 6: -Y local → world up
        };

        Rigidbody _rb;
        int _targetFace;
        Action<int> _onLanded;
        bool _rolling;
        float _rollStartTime;

        void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            if (_rb == null)
            {
                _rb = gameObject.AddComponent<Rigidbody>();
                _rb.useGravity = false;
                _rb.angularDamping = 2f;
                _rb.linearDamping = 0f;
            }
        }

        // Begins a roll. targetFace is 1–6 (the Engine's RNG result).
        // onLanded is called once the die settles with the snapped face number.
        public void Roll(int targetFace, Action<int> onLanded)
        {
            _targetFace = Mathf.Clamp(targetFace, 1, 6);
            _onLanded = onLanded;
            _rolling = true;
            _rollStartTime = Time.time;

            _rb.isKinematic = false;
            _rb.linearVelocity = Vector3.zero;
            _rb.angularVelocity = Vector3.zero;
            _rb.AddTorque(UnityEngine.Random.insideUnitSphere.normalized * SpinImpulse,
                          ForceMode.Impulse);
        }

        void Update()
        {
            if (!_rolling) return;
            if (Time.time - _rollStartTime < MinSpinTime) return;
            if (_rb.angularVelocity.magnitude > SettleThreshold) return;

            // Settled — snap to target face and fire callback.
            _rb.isKinematic = true;
            transform.localRotation = FaceUp[_targetFace];
            _rolling = false;

            var cb = _onLanded;
            _onLanded = null;
            cb?.Invoke(_targetFace);
        }
    }
}
