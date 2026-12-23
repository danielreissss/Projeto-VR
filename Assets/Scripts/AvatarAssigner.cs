using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Meta.XR.Movement.Networking.NGO;
using Oculus.Interaction.Locomotion;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Dá um avatar e um ponto de entrada diferentes para cada jogador. O servidor escolhe o avatar menos
/// usado da lista do NetworkCharacterSpawnerNGO e o ponto mais distante de quem já está na sala.
/// O cliente vai até o ponto e pede o spawn com o índice do avatar.
/// Coloque no mesmo GameObject do spawner, com "Load Character When Connected" desmarcado.
/// </summary>
[RequireComponent(typeof(NetworkCharacterSpawnerNGO))]
public class AvatarAssigner : NetworkBehaviour
{
    // Só no servidor: jogador -> índice do avatar
    private readonly Dictionary<ulong, int> _avatarPorJogador = new();
    // Só no servidor: jogador -> índice do ponto de entrada
    private readonly Dictionary<ulong, int> _pontoPorJogador = new();
    private NetworkCharacterSpawnerNGO _spawner;
    private Coroutine _entrada;
    // Quem reconecta continua onde estava
    private bool _jaPosicionado;

    [Tooltip("Onde os jogadores entram, no nível do chão. A seta azul (Z) é para onde eles olham.")]
    [SerializeField] private Transform[] pontosDeEntrada = new Transform[0];

    private void Awake() => _spawner = GetComponent<NetworkCharacterSpawnerNGO>();

    public override void OnNetworkSpawn()
    {
        if (IsServer) NetworkManager.OnClientDisconnectCallback += LiberarJogador;
        // O servidor dedicado não é cliente, então não ganha avatar
        if (IsClient) PedirAvatar();
    }

    public override void OnNetworkDespawn()
    {
        if (IsServer) NetworkManager.OnClientDisconnectCallback -= LiberarJogador;
        _avatarPorJogador.Clear();
        _pontoPorJogador.Clear();
    }

    public void PedirAvatar() => PedirAvatarRpc();

    private void LiberarJogador(ulong clientId)
    {
        _avatarPorJogador.Remove(clientId);
        _pontoPorJogador.Remove(clientId);
    }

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

        if (!_pontoPorJogador.TryGetValue(clientId, out int ponto))
        {
            ponto = EscolherPonto(clientId);
            _pontoPorJogador[clientId] = ponto;
        }

        Debug.Log($"[AvatarAssigner] Jogador {clientId} recebeu o avatar {indice} ({_spawner.CharacterRetargeterPrefabs[indice].name}) e o ponto de entrada {ponto}");
        EntrarRpc(indice, ponto, RpcTarget.Single(clientId, RpcTargetUse.Temp));
    }

    // Devolve o ponto mais distante dos outros jogadores, ou -1 se a cena não tiver pontos
    private int EscolherPonto(ulong clientId)
    {
        // Conta o ponto reservado, porque o avatar de quem acabou de entrar demora a aparecer,
        // e a posição atual, porque os jogadores andam pela sala
        var ocupadas = _pontoPorJogador.Values.Where(p => p >= 0)
            .Select(p => pontosDeEntrada[p].position)
            .Concat(FindObjectsByType<NetworkCharacterBehaviourNGO>(FindObjectsSortMode.None)
                .Where(avatar => avatar.OwnerClientId != clientId)
                .Select(avatar => avatar.transform.position))
            .ToList();

        int melhor = -1;
        float maiorDistancia = -1f;
        for (int i = 0; i < pontosDeEntrada.Length; i++)
        {
            float distancia = ocupadas.Count == 0
                ? float.MaxValue
                : ocupadas.Min(o => Vector3.Distance(o, pontosDeEntrada[i].position));
            if (distancia > maiorDistancia)
            {
                maiorDistancia = distancia;
                melhor = i;
            }
        }
        return melhor;
    }

    [Rpc(SendTo.SpecifiedInParams)]
    private void EntrarRpc(int indice, int ponto, RpcParams rpcParams)
    {
        if (_entrada != null) StopCoroutine(_entrada);
        _entrada = StartCoroutine(Entrar(indice, ponto));
    }

    // Move o jogador antes de criar o avatar, para os outros não o verem aparecer no centro da sala
    private IEnumerator Entrar(int indice, int ponto)
    {
        if (!_jaPosicionado && ponto >= 0 && ponto < pontosDeEntrada.Length)
        {
            yield return MoverJogador(pontosDeEntrada[ponto]);
            _jaPosicionado = true;
        }

        _entrada = null;
        if (!IsSpawned) yield break;
        _spawner.SelectedCharacterIndex = indice;
        _spawner.SpawnCharacter();
    }

    // O avatar segue o OVRCameraRig, então quem precisa ir até o ponto é o rig
    private static IEnumerator MoverJogador(Transform destino)
    {
        var rig = FindFirstObjectByType<OVRCameraRig>();
        if (rig == null) yield break;
        Transform cabeca = rig.centerEyeAnchor;

        // A conta usa a posição real da cabeça. Sem óculos (testes no PC), ela nunca chega.
        float limite = Time.realtimeSinceStartup + 2f;
        while (cabeca.localPosition == Vector3.zero && Time.realtimeSinceStartup < limite)
            yield return null;

        float giro = destino.eulerAngles.y;
        var locomotor = FindFirstObjectByType<FirstPersonLocomotor>();
        if (locomotor != null)
        {
            // O locomotor tem a própria cápsula de colisão, então pedimos um teleporte a ele
            locomotor.HandleLocomotionEvent(new LocomotionEvent(0,
                new Pose(destino.position, Quaternion.Euler(0f, giro, 0f)),
                LocomotionEvent.TranslationType.Absolute, LocomotionEvent.RotationType.Absolute));
            // Ele só move o rig no fim do quadro
            yield return null;
            yield return null;
        }

        // Sem locomotor, ou se ele não respondeu (em -batchmode o fim do quadro não acontece), move o rig direto
        Vector3 falta = destino.position - cabeca.position;
        falta.y = 0f;
        if (falta.magnitude > 0.5f)
        {
            rig.transform.RotateAround(cabeca.position, Vector3.up, giro - cabeca.eulerAngles.y);
            falta.y = destino.position.y - rig.transform.position.y;
            rig.transform.position += falta;
        }
    }

    private void OnDrawGizmos()
    {
        if (pontosDeEntrada == null) return;
        foreach (Transform ponto in pontosDeEntrada)
        {
            if (ponto == null) continue;
            Gizmos.color = Color.green;
            Gizmos.DrawWireSphere(ponto.position, 0.3f);
            Gizmos.color = Color.blue;
            Gizmos.DrawRay(ponto.position, ponto.forward * 0.6f);
        }
    }
}
