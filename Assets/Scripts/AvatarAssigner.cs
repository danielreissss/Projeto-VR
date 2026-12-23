using System.Collections.Generic;
using System.Linq;
using Meta.XR.Movement.Networking.NGO;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Dá um avatar diferente para cada jogador que entra. O servidor escolhe o avatar menos usado
/// da lista do NetworkCharacterSpawnerNGO e o cliente pede o spawn com esse índice.
/// Coloque no mesmo GameObject do spawner, com "Load Character When Connected" desmarcado.
/// </summary>
[RequireComponent(typeof(NetworkCharacterSpawnerNGO))]
public class AvatarAssigner : NetworkBehaviour
{
    // Só no servidor: jogador -> índice do avatar
    private readonly Dictionary<ulong, int> _avatarPorJogador = new();
    private NetworkCharacterSpawnerNGO _spawner;

    private void Awake() => _spawner = GetComponent<NetworkCharacterSpawnerNGO>();

    public override void OnNetworkSpawn()
    {
        if (IsServer) NetworkManager.OnClientDisconnectCallback += LiberarAvatar;
        // O servidor dedicado não é cliente, então não ganha avatar
        if (IsClient) PedirAvatar();
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer) NetworkManager.OnClientDisconnectCallback -= LiberarAvatar;
        _avatarPorJogador.Clear();
    }

    public void PedirAvatar() => PedirAvatarRpc();

    private void LiberarAvatar(ulong clientId) => _avatarPorJogador.Remove(clientId);

    [Rpc(SendTo.Server, RequireOwnership = false)]
    private void PedirAvatarRpc(RpcParams rpcParams = default)
    {
        int total = _spawner.CharacterRetargeterPrefabs.Length;
        if (total == 0)
        {
            Debug.LogError("[AvatarAssigner] Nenhum avatar na lista do NetworkCharacterSpawnerNGO.");
            return;
        }

        ulong clientId = rpcParams.Receive.SenderClientId;
        // Um pedido repetido mantém o avatar que o jogador já tinha
        if (!_avatarPorJogador.TryGetValue(clientId, out int indice))
        {
            indice = Enumerable.Range(0, total)
                .OrderBy(i => _avatarPorJogador.Values.Count(usado => usado == i))
                .First();
            _avatarPorJogador[clientId] = indice;
        }

        Debug.Log($"[AvatarAssigner] Jogador {clientId} recebeu o avatar {indice} ({_spawner.CharacterRetargeterPrefabs[indice].name})");
        ReceberAvatarRpc(indice, RpcTarget.Single(clientId, RpcTargetUse.Temp));
    }

    [Rpc(SendTo.SpecifiedInParams)]
    private void ReceberAvatarRpc(int indice, RpcParams rpcParams)
    {
        _spawner.SelectedCharacterIndex = indice;
        _spawner.SpawnCharacter();
    }
}
