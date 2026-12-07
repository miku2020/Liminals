/*
File: PortalCollisionLimiter.cs
Desc: Limits collision between portal sides
Auth: Semi
*/

using UnityEngine;

public class PortalCollisionLimiter : MonoBehaviour
{
    private Collider collider;
    private Portal portal;
    private Portal linked;


    private void Start()
    {
        collider = GetComponent<Collider>();
        portal = transform.parent.GetComponent<Portal>();
        linked = portal.GetLinked();
    }

    public void ScaleTriggerZone(float z) { transform.localScale = new(transform.localScale.x, transform.localScale.x, z); }

    private void OnTriggerEnter(Collider other)
    {
        var travellers = portal.GetPortables();

        foreach (var trav in travellers)
        {
            if (!portal.SameSideOfPortal(other.transform.position, trav.transform.position)) Physics.IgnoreCollision(other, trav.GetComponent<Collider>(), true);
        }
    }
    private void OnTriggerExit(Collider other)
    {
        var travellers = portal.GetPortables();
        foreach (var trav in travellers) Physics.IgnoreCollision(other, trav.GetComponent<Collider>(), false);
    }
}
