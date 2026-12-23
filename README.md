# Projeto VR Multiplayer — Consultório VR

Projeto Unity de realidade virtual para Meta Quest, com cinco avatares, servidor dedicado Linux e chat de voz em tempo real.

## Estado atual

- Cenário do consultório com área externa.
- Servidor dedicado Linux: os óculos entram como clientes e reconectam sozinhos se a conexão cair.
- Um avatar diferente para cada jogador, até cinco. Do sexto em diante, os avatares se repetem.
- Oito pontos de entrada: cada jogador nasce no ponto mais distante de quem já está na sala.
- Chat de voz entre todos os jogadores, com relay pelo servidor.

## Baixar e instalar

As builds prontas ficam em [Releases](https://github.com/danielreissss/Projeto-VR/releases). A versão atual é a [servidor-v3](https://github.com/danielreissss/Projeto-VR/releases/tag/servidor-v3):

| Arquivo | Onde usar |
|---|---|
| `ConsultorioServer_v3.zip` | Servidor Linux |
| `ConsultorioVR_v3.apk` | Meta Quest |

Atualize o servidor e todos os óculos juntos. Versões diferentes não funcionam entre si.

### Servidor Linux

```bash
mkdir -p ~/consultorio_v3 && cd ~/consultorio_v3
wget https://github.com/danielreissss/Projeto-VR/releases/download/servidor-v3/ConsultorioServer_v3.zip
unzip -o ConsultorioServer_v3.zip
chmod +x ConsultorioServer.x86_64
nohup ./ConsultorioServer.x86_64 -logFile server.log -port 7777 > /dev/null 2>&1 &
```

Pare a versão anterior antes de iniciar a nova, porque as duas usam a porta UDP 7777. Para conferir se o servidor subiu:

```bash
ss -ulpn | grep 7777
grep "SERVIDOR DEDICADO" server.log
```

### Meta Quest

Com o modo desenvolvedor ativo e o óculos no USB do computador:

```bash
adb install -r ConsultorioVR_v3.apk
```

Abra o app em **Biblioteca > Fontes desconhecidas** e aceite a permissão de microfone. Ele conecta sozinho no IP configurado na cena.

Firewall, troca de IP sem refazer a build e solução de problemas estão em [`docs/SERVIDOR-LINUX.md`](docs/SERVIDOR-LINUX.md).

## Requisitos

- Unity `6000.0.39f1`;
- módulo **Android Build Support** (com OpenJDK e Android SDK & NDK Tools);
- módulo **Linux Dedicated Server Build Support**, para gerar o servidor;
- Git LFS, para baixar os assets do repositório;
- Meta Quest 3 ou outro dispositivo Android XR compatível;
- Oculus/Meta XR SDK `85.0.0`;
- Netcode for GameObjects `1.14.1`;
- Unity Transport e Input System configurados pelo projeto;
- dois ou mais dispositivos para testar o multiplayer;
- rede local acessível pelos dispositivos quando o teste for feito por LAN.

Use a mesma versão do Unity indicada em `ProjectSettings/ProjectVersion.txt`. Versões diferentes podem atualizar arquivos de configuração e causar incompatibilidades nos pacotes XR.

## Pacotes principais

Os pacotes estão definidos em `Packages/manifest.json` e incluem:

- Meta XR Interaction SDK e Movement;
- XR Management e OpenXR;
- Input System;
- Netcode for GameObjects;
- Unity Transport;
- Multiplayer Tools e Multiplayer Services;
- Universal Render Pipeline;
- AI Navigation;
- Timeline e Visual Scripting.

O arquivo `Packages/packages-lock.json` registra as versões resolvidas. Não substitua os arquivos `Packages` de outro projeto sem comparar as versões, porque os projetos auxiliares usam combinações diferentes de SDK, URP e XR.

## Estrutura do projeto

```text
Assets/
├── Scenes/              Cenas principais e cenas de teste
├── VoiceChat/           VoiceSender, VoiceReceiver, VoiceManager e diagnóstico
├── Scripts/             Conexão, avatares, pontos de entrada e controle de rede
├── Editor/              Menu Build (servidor Linux e APK)
├── AvatarNina/          Avatar Nina e as variações verde e vinho
├── Avatars/             Avatar Meta, avatar Isa e outros modelos
├── MetaXR/              Recursos do Meta XR
├── Oculus/              Configurações e recursos Oculus
├── Prefabs/             Prefabs reutilizáveis
├── Consultorio/         Recursos do cenário principal
├── AssetsExternos/      Cenários, materiais e modelos externos
└── Settings/            Configurações gráficas e URP
Packages/                Dependências do Unity
ProjectSettings/        XR, Android, input, cenas e configurações do projeto
```

As pastas geradas pelo Unity, como `Library`, `Temp`, `Logs`, `Obj`, `.utmp`, `Build` e `UserSettings`, não fazem parte do código-fonte versionado.

## Cenas

| Cena | Uso | Build Settings |
|---|---|---:|
| `Assets/Scenes/ConsultorioFinal.unity` | Cena principal integrada, com multiplayer, avatares e chat de voz | Ativa |
| `Assets/Scenes/Consultorio-v0.3.unity` | Versão anterior do consultório | Desativada |
| `Assets/Scenes/testeConectaIpAutomatico.unity` | Teste de conexão automática por IP | Desativada |
| `Assets/Scenes/testeMeta.unity` | Testes de integração Meta XR | Desativada |
| `Assets/Scenes/testeMeuMatchmaking.unity` | Testes de matchmaking | Desativada |
| `Assets/Scenes/testeSpawner.unity` | Testes de spawn e sincronização | Desativada |
| `Assets/Scenes/SampleScene.unity` | Cena padrão/teste do Unity | Desativada |

A cena principal conecta no IP do campo `Host Ip Address` do componente `LanDirectConnect`. Com o campo vazio, o aplicativo entra como Host.

## Chat de voz

O sistema de voz está em `Assets/VoiceChat`:

- `VoiceSender.cs`: solicita a permissão de microfone, captura o áudio e envia pacotes;
- `VoiceManager.cs`: registra a mensagem `VoicePacket`, faz o relay pelo servidor e associa voz aos avatares;
- `VoiceReceiver.cs`: recebe, decodifica e reproduz o áudio de cada jogador remoto;
- `VoiceDebugVR.cs`: mostra informações de microfone, rede, ownership, spawn e volume.

O fluxo de comunicação é:

```text
Microfone do jogador
        ↓
VoiceSender
        ↓  VoicePacket / Netcode
Servidor faz o relay
        ↓
VoiceManager
        ↓
VoiceReceiver no avatar remoto
        ↓
Áudio espacializado no ambiente VR
```

O áudio usa o codec Opus em 24 kHz, no modo `OPUS_APPLICATION_RESTRICTED_LOWDELAY`. Não troque para o modo VOIP: nessa taxa, a biblioteca usada pelo projeto gera pacotes mudos.

No Quest, a permissão de microfone deve ser concedida no dispositivo. O sistema aguarda a permissão e a disponibilidade do dispositivo antes de iniciar a captura.

## Multiplayer

O projeto usa Netcode for GameObjects. A cena principal depende destes scripts:

- `LanDirectConnect.cs`: inicia o servidor dedicado, o Host ou o cliente, e reconecta o cliente quando a conexão cai;
- `AvatarAssigner.cs`: no servidor, escolhe o avatar e o ponto de entrada de cada jogador; no cliente, leva o jogador até o ponto e cria o avatar.

Os outros scripts de conexão em `Assets/Scripts` são usados nas cenas de teste.

Para adicionar um avatar, coloque o prefab na lista do `NetworkCharacterSpawnerNGO`. Para mudar onde os jogadores nascem, mova os objetos dentro de `Pontos de Entrada`, na cena principal.

Mantenha `Enable Scene Management` ligado no `NetworkManager`. Sem ele, os clientes conectam, mas os avatares não aparecem com o servidor dedicado.

## Gerar as builds

No Unity, use o menu **Build**:

- `Build > Servidor Linux (Dedicated Server)` gera `Builds/LinuxServer/`;
- `Build > APK Meta Quest (Android)` gera `Builds/Android/ConsultorioVR.apk`.

Pela linha de comando, com o Unity fechado:

```powershell
Unity -batchmode -quit -projectPath . -buildTarget Linux64 -executeMethod ServerBuild.BuildLinuxServer
Unity -batchmode -quit -projectPath . -buildTarget Android -executeMethod ServerBuild.BuildAndroidApk
```

Gere o servidor e o APK sempre a partir do mesmo commit.

## Integração e versionamento

Os arquivos `.meta` devem ser mantidos junto com seus assets. Eles preservam os GUIDs usados por cenas, prefabs e materiais.

Não versionar ou copiar para o repositório:

- `Library/`;
- `Temp/`;
- `Logs/`;
- `Obj/`;
- `.utmp/`;
- `UserSettings/`;
- builds gerados;
- a pasta local `Outros projetos/`, usada somente como fonte da unificação.

Para conferir as alterações antes de um commit:

```powershell
git status
git diff --check
git diff --stat
```

## Validação

Testado em simulação no PC, com um servidor dedicado e cinco clientes:

- cinco avatares diferentes, cada um no seu ponto de entrada, vistos por todos os jogadores;
- voz recebida entre todos os jogadores;
- avatares, posições e voz de volta depois de reiniciar o servidor.

Falta validar com os óculos: microfone real, movimento do corpo, teleporte até o ponto de entrada e a build Linux rodando na rede do laboratório.
