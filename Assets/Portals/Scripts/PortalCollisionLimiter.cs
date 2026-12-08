/*
File: PortalCollisionLimiter.cs
Desc: Limits collision between portal sides
Auth: Semi
*/

using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting;

public class PortalCollisionLimiter : MonoBehaviour
{
    private Collider collider;
    private Portal portal;
    private Portal linked;
    private List<Collider> colliders = new();

    private void Start()
    {
        collider = GetComponent<Collider>();
        collider.isTrigger = true;
        portal = transform.parent.GetComponent<Portal>();
        linked = portal.GetLinked();
    }

    public void ScaleTriggerZone(float z) { transform.localScale = new(1, 1, z); }

    private void OnTriggerEnter(Collider other)
    {
        bool isPortable = other.gameObject.TryGetComponent<PortableObject>(out PortableObject portableOther);
        foreach (var col in colliders)
        {
            if (isPortable || col.gameObject.TryGetComponent<PortableObject>(out PortableObject portableCol))
            {
                if (!portal.SameSideOfPortal(other.transform.position, col.transform.position))
                {
                    Physics.IgnoreCollision(other, col, true);
                }
            }
        }
        colliders.Add(other);
    }
    private void OnTriggerExit(Collider other)
    {
        colliders.Remove(other);
        bool stopped = false;
        foreach (var col in colliders)
        {
            Physics.IgnoreCollision(other, col, false);
            stopped = true;
        }
    }

    private void OnTriggerStay(Collider other)
    {
        bool isPortable = other.gameObject.TryGetComponent<PortableObject>(out PortableObject portableOther);
        foreach (var col in colliders)
        {
            if (portal.SameSideOfPortal(other.transform.position, col.transform.position)) Physics.IgnoreCollision(other, col, false);
            else if (isPortable || col.gameObject.TryGetComponent<PortableObject>(out var temp)) Physics.IgnoreCollision(other, col, true);
        }
    }
}
