using System;
using Core;
using Core.Item;
using Core.Items;
using Core.TileEntities;
using Player;
using TMPro;
using UnityEngine;

public class DPFlowMeterUI : MonoBehaviour
{
    [SerializeField] private GameObject root;
    [SerializeField] private TextMeshProUGUI volumeText;
    [SerializeField] private TextMeshProUGUI pressureText;
    [SerializeField] private TextMeshProUGUI capacityText;
    [SerializeField] private TextMeshProUGUI fluidTypeText;

    private ChunkManager cm;

    private PlayerEntity playerEntity;

    private Vector3Int targetPos;
    private bool hasTarget;
    
    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Awake()
    {
        playerEntity = FindAnyObjectByType<PlayerEntity>();
        cm = FindAnyObjectByType<ChunkManager>();
    }

    private void Start()
    {
        root.SetActive(false);
    }

    private void OnEnable()
    {
        DPFlowMeter.OnMesurment += ReceiveMeasurement;
    }

    private void OnDisable()
    {
        DPFlowMeter.OnMesurment -= ReceiveMeasurement;
    }

    private void ReceiveMeasurement(Vector3Int pos)
    {
        targetPos = pos;
        hasTarget = true;
    }

    // Update is called once per frame
    void Update()
    {
        ItemStack heldStack = playerEntity.GetHeldItemStack();

        if (!heldStack.IsEmpty && heldStack.Item.id == ItemDatabase.DPFlowMeter.id)
        {
            root.SetActive(true);
            UpdateMeter();
        }
        else if (root.activeInHierarchy)
        {
            root.SetActive(false);
        }
    }

    private void UpdateMeter()
    {
        if (!hasTarget)
            return;

        TileEntity tile = cm.GetTileEntity(targetPos);
        
        if (tile == null)
            return;

        if (tile is TankTile tank)
        {
            var storage = tank.Storage;

            volumeText.text = "Volume: " + storage.StoredAmount;
            pressureText.text = "Pressure: " + storage.OutletPressure;
            capacityText.text = "Capacity: " + storage.Capacity;
            fluidTypeText.text = "Fluid Type: " + storage.Fluid;
        }
        else if (tile is PipeTile pipe)
        {
            var network = pipe.Network;

            volumeText.text = "Volume: " + pipe.FluidAmount;
            pressureText.text = "Pressure: " + pipe.Pressure;
            capacityText.text = "Capacity: " + pipe.Capacity;
            fluidTypeText.text = "Fluid Type: " + network.Fluid;
        }
    }
}
