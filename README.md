# Projeto TCC — RV para ensino de Inglês

Aplicação de Realidade Virtual para **Meta Quest 3S**, onde comandos de voz em
inglês disparam mecânicas no ambiente. Construída em Unity com o Meta Voice SDK
(Wit.ai) para reconhecimento de fala.

## Requisitos

| Item | Versão |
|---|---|
| Unity | **6000.3.20f1** (exata — o projeto usa a plataforma "Meta Quest") |
| Módulo | Android Build Support (+ OpenJDK e Android SDK/NDK) |
| Headset | Meta Quest 3S com **Modo de Desenvolvedor ativado** |
| Render pipeline | URP 17.3.0 |

## Setup após clonar

### 1. Reimportar os packs da Asset Store

A maior parte dos assets 3D **não é versionada** (~1,4 GB). Depois de clonar,
importe estes packs pela *Asset Store / Package Manager* com a conta que tem as
licenças:

- FANTASTIC - Dungeon Pack
- Fantastic Dungeon Pack
- Furniture
- AlchemyLabProps
- Multistory Dungeons 2

Os GUIDs vêm dentro do `.unitypackage`, então as referências das cenas voltam a
resolver sozinhas — desde que a **mesma versão** do pack seja importada. Se algo
aparecer como *Missing Prefab*, foi uma versão diferente.

**`BK_AlchemistHouse` é a exceção: ele *é* versionado** (1,5 GB) e não precisa
ser reimportado. O pack carrega correções feitas à mão que se perdiam a cada
reimportação — ver a seção seguinte. Se você reimportá-lo por cima, o git vai
acusar os arquivos como modificados; nesse caso descarte as mudanças
(`git checkout -- "Assets/BK_AlchemistHouse"`) para recuperar as correções.

### 1b. Correções aplicadas dentro do BK_AlchemistHouse

Estas já estão no repositório — a seção existe para documentar o que foi mudado
e por quê, já que são divergências em relação ao pack original da Asset Store.

**Collider do DragonSkull.** O prefab `Prefabs/Items/Organic/DragonSkull.prefab`
vinha sem collider nenhum — só GameObject, Transform, MeshRenderer e MeshFilter.
Com o Rigidbody que a cena adiciona, o objeto não tinha nada para bater no chão e
caía para sempre; e sem collider também não era agarrável. Foi adicionado um
`MeshCollider` com **Convex** ligado (obrigatório para Rigidbody não-kinematic),
apontando para o mesmo mesh do MeshFilter — igual ao que os irmãos `Skull01b` e
`Skull02` já traziam de fábrica.

**Shader de refração → URP.** O pack traz `Custom/Refraction`
(`Resources/Shaders/Refraction.shader`), escrito para o **Built-in Render
Pipeline**. Ele usa `GrabPass{}`, que não existe em URP, e o console era inundado
com milhares de:

```
ShaderLab::GrabPasses::ApplyGrabPassMainThread can't be called from a job thread!
```

O shader destes 3 materiais foi trocado para `Universal Render Pipeline/Lit`:

| Material | Configuração no URP/Lit |
|---|---|
| `Textures/Furniture/Materials/GlassRefraction.mat` | Surface Type **Transparent**, alpha 0.22, Smoothness 0.85, normal map preservado |
| `Textures/Items/Jar/Materials/Jar01.mat` | Surface **Opaque** + **Alpha Clipping** on, Threshold 0.112, Metallic map preservado |
| `Textures/Items/Jar/Materials/LiquidJar.mat` | Surface Type **Transparent**, cor âmbar alpha 0.53, Smoothness 0.95, Metallic 0.25 |

Perde-se o efeito de refração do vidro — que não era suportado em URP de qualquer
forma —, mas os objetos renderizam corretamente e o erro desaparece. Isso importa
para o build do Quest: o shader também não funciona no Vulkan/Android.

### 2. Abrir o projeto

Abra pelo Unity Hub. A primeira importação demora (reimport completo dos assets).

### 3. Conferir a plataforma de build

`File > Build Profiles` → perfil **Meta Quest**. O script
`Assets/Editor/Quest3SBuildSetup.cs` automatiza parte da configuração.

## Estrutura

```
Assets/
├── Editor/
│   └── Quest3SBuildSetup.cs        # automação da configuração de build p/ Quest
├── Scenes/
│   ├── GameScene.unity             # cena principal (a única no Build Settings)
│   └── HandsDemoScene.unity        # cena de testes de mãos, desativada no build
├── Scripts/
│   ├── VoiceCommandBehaviour.cs    # classe base dos comandos de voz de uma frase
│   ├── ContinuousVoiceActivation.cs# mantém o microfone ativo continuamente
│   ├── VoiceCaptionHud.cs          # legenda in-headset da fala capturada (UI.Text)
│   ├── SpokenText.cs               # helpers de parsing do texto transcrito pelo Wit
│   ├── BuiltinFont.cs              # acha uma fonte para a UI construída em runtime
│   ├── AssemblyInfo.cs             # marca a assembly como Conduit-enabled p/ o Voice SDK
│   ├── CubeVoiceColorController.cs # "Left Green" → recolore os cubos
│   ├── CubeColor.cs / CubeSide.cs
│   ├── FireballVoiceController.cs  # "Fire Ball" → dispara esfera vermelha
│   ├── Fireball.cs
│   ├── StoneWallVoiceController.cs # "Stone Wall" → ergue parede temporária
│   ├── StoneWall.cs
│   ├── CharacterVoiceResponder.cs  # faz um personagem responder o jogador em voz alta
│   └── CharacterSpeechBubble.cs    # balão de fala flutuando sobre o personagem
└── Resources/
    └── tcc_cube_voice_control.asset # configuração do Wit.ai
```

## Comandos de voz implementados

| Frase | Efeito |
|---|---|
| `Left Green`, `Right Blue`, … | Recolore o cubo do lado indicado |
| `Fire Ball` | Dispara uma esfera vermelha da mão direita ou do controle |
| `Stone Wall` | Ergue uma parede marrom temporária na direção do olhar |

O NLU do Wit.ai retorna intents vazias (bug da plataforma), então o texto
transcrito é interpretado em C#, com tolerância a homófonos.

## Wit.ai

Tudo é versionado, então o projeto já abre funcionando depois do clone:

| Arquivo | Contém |
|---|---|
| `Assets/Resources/tcc_cube_voice_control.asset` | **client access token** — o de runtime, que vai dentro do APK de qualquer forma |
| `ProjectSettings/wit.config` | **server token** — acesso de gerenciamento ao app no Wit.ai: treinar, exportar, apagar |
| `ProjectSettings/WitConfigExports/` | exports da configuração do app (3 zips, 13 KB) |

> ⚠️ **Por isso este repositório precisa continuar privado.** Se um dia for
> torná-lo público, gere tokens novos no painel do Wit.ai **antes** — apagar os
> arquivos na hora não resolve, porque os tokens antigos ficam no histórico do
> git para sempre.

## Build e deploy

1. `File > Build Profiles` → **Meta Quest** → *Build*
2. Instalar no headset: `adb install -r caminho/do/arquivo.apk`

Se o `adb` não enxergar o headset, confirme que o **Modo de Desenvolvedor** está
ligado no app Meta Horizon e que a permissão de depuração USB foi aceita dentro
do headset.
