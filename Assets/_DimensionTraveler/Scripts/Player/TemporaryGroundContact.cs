using System;
using System.Collections.Generic;
using UnityEngine;

namespace DimensionTraveler.Player
{
    // Temporary static-floor contact check, to be replaced by the future Ground Detector.
    // No platform identity, projection, dimension rules or grace period are exposed.
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class TemporaryGroundContact : MonoBehaviour
    {
        private const float MinimumUpwardNormal = 0.65f;
        private readonly HashSet<Collider> floorContacts = new HashSet<Collider>();
        private bool reportedGrounded;

        public event Action<bool> GroundedChanged;

        public bool IsGrounded
        {
            get
            {
                if (!isActiveAndEnabled)
                    return false;
                foreach (var collider in floorContacts)
                {
                    if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy
                        && !collider.isTrigger && collider.attachedRigidbody == null)
                        return true;
                }
                return false;
            }
        }

        public void ClearOnJump()
        {
            floorContacts.Clear();
            NotifyGroundedChange();
        }

        private void OnCollisionEnter(Collision collision)
        {
            UpdateContact(collision);
        }

        private void OnCollisionStay(Collision collision)
        {
            UpdateContact(collision);
        }

        private void OnCollisionExit(Collision collision)
        {
            floorContacts.Remove(collision.collider);
            NotifyGroundedChange();
        }

        private void OnDisable()
        {
            floorContacts.Clear();
            NotifyGroundedChange();
        }

        private void UpdateContact(Collision collision)
        {
            if (!isActiveAndEnabled)
                return;
            if (collision.rigidbody == null && collision.articulationBody == null)
            {
                for (var i = 0; i < collision.contactCount; i++)
                {
                    if (collision.GetContact(i).normal.y >= MinimumUpwardNormal)
                    {
                        floorContacts.Add(collision.collider);
                        NotifyGroundedChange();
                        return;
                    }
                }
            }
            floorContacts.Remove(collision.collider);
            NotifyGroundedChange();
        }

        private void NotifyGroundedChange()
        {
            var grounded = IsGrounded;
            if (reportedGrounded == grounded)
                return;
            reportedGrounded = grounded;
            GroundedChanged?.Invoke(grounded);
        }
    }
}
