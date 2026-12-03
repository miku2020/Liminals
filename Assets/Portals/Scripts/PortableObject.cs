/*
File: PortableObject.cs
Desc: Object teleporting between portals
Auth: Semi
*/
using UnityEngine;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting;

[RequireComponent(typeof(Rigidbody), typeof(Renderer))]
public class PortableObject : MonoBehaviour
{
    public GameObject graphicsClone {  get; set; } = null;
    public Vector3 previousOffsetFromPortal { get; set; }

    public Material[] materials {  get; set; }
    public Material[] cloneMaterials { get; set; }
    private Rigidbody rigidbody;

    private void Awake()
    {
        rigidbody = GetComponent<Rigidbody>();        
    }

    private void Start()
    {
        var renderer = GetComponent<Renderer>();
        foreach (var material in renderer.materials) material.shader = Shader.Find("Custom/Slice");
    }

    public virtual void Teleport(Transform fromPortal, Transform toPortal, Vector3 pos, Quaternion rot)
    {
        rigidbody.linearVelocity = Quaternion.FromToRotation(fromPortal.forward, toPortal.forward) * rigidbody.linearVelocity;
        transform.position = pos;
        transform.rotation = rot;

    }

    public virtual void EnterPortalCollider() 
    {

        if (graphicsClone == null)
        {
            graphicsClone = new(this.name + " graphic clone");
            var meshFilter = graphicsClone.AddComponent<MeshFilter>();
            var meshRend = graphicsClone.AddComponent<MeshRenderer>();
            var copyCollider = graphicsClone.AddComponent<MeshCollider>();
            meshFilter.mesh = this.GetComponent<MeshFilter>().sharedMesh;
            meshRend.SetMaterials(this.GetComponent<MeshRenderer>().sharedMaterials.ToList());
            copyCollider.sharedMesh = meshFilter.mesh;
            copyCollider.enabled = false;

            graphicsClone.transform.parent = this.gameObject.transform.parent;
            graphicsClone.transform.localScale = this.gameObject.transform.localScale;
            materials = GetMaterials(this.gameObject);
            cloneMaterials = GetMaterials(graphicsClone);
        }
        else
        {
            graphicsClone.transform.parent = this.gameObject.transform.parent;
            graphicsClone.transform.localScale = this.gameObject.transform.localScale;
            graphicsClone.SetActive(true);
        }
    }

    public virtual void ExitPortalCollider() 
    {
        graphicsClone.SetActive(false);

        for (int i = 0; i < materials.Length; i++)
        {
            materials[i].SetVector("sliceNormal", Vector3.zero);
        }
    }

    public void SetSliceOffsetDst(float dst, bool clone)
    {
        for (int i = 0; i < materials.Length; i++)
        {
            if (clone) cloneMaterials[i].SetFloat("sliceOffset", dst);
            else materials[i].SetFloat("sliceOffset", dst);
        }
    }

    private Material[] GetMaterials(GameObject obj)
    {
        var renderers = obj.GetComponentsInChildren<Renderer>();
        var matList = new List<Material>();
        foreach (Renderer renderer in renderers)
        {
            foreach (Material mat in renderer.materials) matList.Add(mat);
        }

        return matList.ToArray();
    }
}
