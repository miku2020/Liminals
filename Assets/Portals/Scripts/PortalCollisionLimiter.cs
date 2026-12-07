/*
File: PortalCollisionLimiter.cs
Desc: Limits collision between portal sides
Auth: Semi
*/

using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;

public class PortalCollisionLimiter : MonoBehaviour
{
    private Collider collider;
    private Portal portal;
    private Portal linked;
    private List<Collider> colliders = new();

    private void Start()
    {
        collider = GetComponent<Collider>();
        portal = transform.parent.GetComponent<Portal>();
        linked = portal.GetLinked();
    }

    public void ScaleTriggerZone(float z) { transform.localScale = new(1, 1, z); }

    private void OnTriggerEnter(Collider other)
    {
        colliders.Add(other);

        foreach (var col in colliders)
        {
            if (!portal.SameSideOfPortal(other.transform.position, col.transform.position)) Physics.IgnoreCollision(other, col, true);
        }
    }
    private void OnTriggerExit(Collider other)
    {
        colliders.Remove(other);
        foreach (var col in colliders) Physics.IgnoreCollision(other, col, false);
    }
}
