using Core;
using Core.Block;
using Core.Item;
using UnityEngine;

public class BlockSelector : MonoBehaviour
{

    public Camera playerCamera;

    public Vector3Int highlightedBlock;
    
    public float maxDistance = 6.0f;
    private bool hasHit;
    private Vector3Int lastHitBlockPos;
    private Vector3Int lastHitNormal;
    public Transform highlightCube;
    private ChunkManager chunkManager;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        chunkManager = FindAnyObjectByType<ChunkManager>();
        GenerateSelectorCube();
    }

    // Update is called once per frame
    void Update()
    {
        CheckForHit();
        UpdateHighLight();
    }
    
    private void CheckForHit()
    {
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        hasHit = chunkManager != null && chunkManager.TryGetBlockHit(ray.origin, ray.direction, maxDistance,
            out lastHitBlockPos, out lastHitNormal);
    }

    private void UpdateHighLight()
    {
        if (hasHit)
        {

            highlightedBlock = lastHitBlockPos;
            highlightCube.gameObject.SetActive(true);
            highlightCube.position = highlightedBlock + Vector3.one * 0.5f;
        }
        else
        {
            highlightCube.gameObject.SetActive(false);
        }
    }

    private void GenerateSelectorCube()
    {
        highlightCube = Instantiate(highlightCube);
        highlightCube.gameObject.SetActive(false);
    }
    

}
