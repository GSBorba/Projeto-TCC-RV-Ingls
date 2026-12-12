# Projeto TCC — RV para ensino de Inglês

Jogo de Realidade Virtual para **Meta Quest 3S** em que o jogador investiga um
crime falando **em inglês**. Ele anda pela casa do alquimista, examina as pistas
com as mãos, interroga os três suspeitos em voz alta e, no fim, faz a acusação.
A fala é reconhecida pelo Meta Voice SDK (Wit.ai).

O conteúdo do jogo (interface, falas, perguntas) é todo em inglês.

---

## Sumário

1. [O que tem no jogo](#o-que-tem-no-jogo)
2. [Requisitos](#requisitos)
3. [Abrir o projeto num computador novo](#abrir-o-projeto-num-computador-novo)
4. [Colocar o jogo no Meta Quest](#colocar-o-jogo-no-meta-quest)
5. [Como jogar (controles)](#como-jogar-controles)
6. [Estrutura do projeto](#estrutura-do-projeto)
7. [Wit.ai e tokens](#witai-e-tokens)
8. [O que é e o que não é versionado](#o-que-é-e-o-que-não-é-versionado)
9. [Correções feitas no pack BK_AlchemistHouse](#correções-feitas-no-pack-bk_alchemisthouse)
10. [Ferramentas de Editor](#ferramentas-de-editor)
11. [Problemas comuns](#problemas-comuns)

---

## O que tem no jogo

### Cenário
A casa do alquimista vem do pack `BK_AlchemistHouse`. A locomoção é por
teleporte, e quase todos os objetos soltos podem ser agarrados. Um objeto
agarrado fica na mesma posição em que foi pego, sem girar para uma pose fixa.

### Suspeitos (interrogatório por voz)
| Personagem | Pasta do modelo | Áudios |
|---|---|---|
| Charles Morgan | `Assets/Personagens/CharlesMorgan` | `Assets/Audio/CharlesMorgan` |
| Elizabeth Vane | `Assets/Personagens/ElizabethVane` | `Assets/Audio/ElizabethVane` |
| Thomas Reed | `Assets/Personagens/ThomasReed` | `Assets/Audio/ThomasReed` |

- Cada suspeito tem uma **zona de conversa**: um círculo no chão, na frente
  dele. Ele só ouve o jogador quando o jogador está dentro desse círculo.
- Quando o jogador faz uma pergunta, a frase transcrita é comparada com a lista
  de perguntas do personagem (componente `CharacterVoiceResponder`). Se alguma
  bater, o personagem toca a resposta gravada e mostra o texto num balão.
- Os balões ficam ao lado da cabeça do personagem. O da esquerda ("YOU")
  mostra o que o jogador disse, e o da direita mostra a resposta, na cor do
  personagem.
- Quando nenhuma pergunta bate, o personagem responde com a fala
  `0-didnt_understand`.
- Os áudios são numerados (`1-name.wav`, `2-relationship.wav`, …) e seguem a
  numeração das respostas do roteiro do interrogatório. Os números 29 e 37 não
  existem.

### Pistas (itens)
Os itens foram modelados no Blender e ficam em `Assets/Itens/<Item>`, com os
prefabs em `Assets/Itens/Prefabs`:

Bilhete · Bule · Carta · Diário · Frasco · Livro · Luvas · Silhueta · Caderno

Todos podem ser agarrados, menos a Silhueta, que é decorativa e não tem
colisão.

### Caderno do jogador
É um caderno de anotações que fica preso na **cintura** do jogador (na frente,
à esquerda). Tem capa e 6 páginas com caixas de seleção, onde o jogador marca o
que descobriu sobre cada suspeito. Os scripts ficam em
`Assets/Scripts/Notebook/`. Os controles estão em [Como jogar](#como-jogar-controles).

### Menu do jogo
O menu tem estas opções:
- **Restart Level**: recarrega a fase.
- **Return to Start**: leva o jogador de volta ao ponto inicial.
- **Settings**: volume e ajuste de altura do jogador, salvos entre sessões.
- **Investigation Board**: a acusação. O jogador escolhe **quem**, **com o quê**
  e **por quê**. Se errar, o jogo mostra quais partes ele acertou e deixa tentar
  de novo.
- **Quit**: sai do jogo.

Restart, Quit e a acusação pedem confirmação (YES/NO).

### Comandos de voz de teste
Esses comandos são da fase inicial do projeto e continuam na cena:

| Frase | Efeito |
|---|---|
| `Left Green`, `Right Blue`, … | Recolore o cubo do lado indicado |
| `Fire Ball` | Dispara uma esfera vermelha da mão direita ou do controle |
| `Stone Wall` | Ergue uma parede temporária na direção do olhar |

> O NLU do Wit.ai devolve as intents vazias (bug da plataforma, wit-ai/wit#2851).
> Por isso o Wit é usado só para transformar a fala em texto, e a
> interpretação da frase é feita em C#, aceitando palavras de som parecido
> (`night|knight` etc.).

---

## Requisitos

| Item | Versão / observação |
|---|---|
| Unity | **6000.3.20f1**, exatamente essa (Unity 6.3 LTS) |
| Módulos do Unity | **Android Build Support**, com **OpenJDK** e **Android SDK & NDK Tools** |
| Headset | Meta Quest 3S (deve funcionar no Quest 3 também) |
| Conta Meta | Com o **Modo de Desenvolvedor** ativado (ver abaixo) |
| Celular | Com o app **Meta Horizon**, para ativar o Modo de Desenvolvedor |
| Cabo | USB-C que transfira dados, não só um cabo de carga |
| Internet | No headset: o reconhecimento de voz (Wit.ai) roda na nuvem |
| Espaço em disco | ~2 GB do repositório, mais alguns GB da pasta `Library/` gerada pelo Unity |

Pacotes principais, que o Unity baixa sozinho:
URP 17.3 · XR Interaction Toolkit 3.3.2 · OpenXR + Meta OpenXR · Meta XR SDK ·
Input System. O **Meta Voice SDK** já vem dentro do repositório, em
`Packages/com.meta.xr.sdk.voice`.

---

## Abrir o projeto num computador novo

1. **Instalar o Unity Hub** e, por ele, o Unity **6000.3.20f1** com os módulos
   *Android Build Support*, *OpenJDK* e *Android SDK & NDK Tools*. Se o Unity já
   estiver instalado sem eles: Unity Hub → *Installs* → engrenagem →
   *Add modules*.
2. **Clonar o repositório**:
   ```
   git clone https://github.com/GSBorba/Projeto-TCC-RV-Ingls.git
   ```
   O repositório é privado, então é preciso entrar com uma conta que tenha
   acesso. O clone baixa cerca de 2 GB e pode demorar.
3. **Abrir pelo Unity Hub**: *Add* → *Add project from disk* → escolher a pasta
   clonada. A primeira abertura reimporta todos os assets e pode levar de 10 a
   30 minutos. Isso é normal.
4. Se o Unity perguntar sobre **Safe Mode** ou sobre erros de compilação na
   primeira abertura, espere o Package Manager terminar de baixar os pacotes. Os
   erros costumam sumir sozinhos depois disso.
5. **Abrir a cena** `Assets/Scenes/GameScene.unity`. É a única cena ativa no
   build.
6. **Trocar a plataforma**: `File > Build Profiles` → selecionar **Meta Quest**
   (ou Android) → **Switch Platform**. Isso também demora na primeira vez.
7. **Conferir as configurações de XR**: o projeto já vem configurado. Se algo
   tiver se perdido, rode o menu **Quest 3S Setup > Configure Project for Quest
   3S**, que reaplica as configurações de Android/XR e pode ser rodado mais de
   uma vez sem problema.

Não é preciso importar nada da Asset Store para o jogo funcionar. Ver
[O que é e o que não é versionado](#o-que-é-e-o-que-não-é-versionado).

### Testar no computador sem headset
Dá para apertar **Play** no Editor para conferir se a cena carrega e se o
console não tem erros. O menu também abre com **Esc**. Para jogar de verdade,
com mãos, voz e teleporte, use o headset (ou o *Meta Quest Link*).

---

## Colocar o jogo no Meta Quest

### 1. Ativar o Modo de Desenvolvedor (só na primeira vez)
1. Crie (ou use) uma organização de desenvolvedor em
   <https://developer.oculus.com/manage/organizations/create/>. É grátis, mas a
   conta Meta precisa estar verificada.
2. No celular, abra o app **Meta Horizon** → *Dispositivos* → seu headset →
   *Configurações do headset* → **Modo de desenvolvedor** → ativar.
3. Reinicie o headset.

### 2. Conectar o headset no computador
1. Ligue o headset e conecte-o ao PC pelo cabo USB-C.
2. **Dentro do headset**, vai aparecer o pedido **"Permitir depuração USB?"**.
   Marque *Sempre permitir neste computador* e aceite. Se o pedido não aparecer,
   desconecte e conecte o cabo de novo.
3. No Unity, em `File > Build Profiles` → **Meta Quest**, o headset deve
   aparecer em **Run Device**. Se não aparecer, clique em *Refresh*.

### 3. Gerar o APK e instalar
**Jeito mais simples:** `File > Build Profiles` → **Meta Quest** → escolher o
headset em *Run Device* → **Build And Run**. O Unity pede um lugar para salvar o
`.apk` (uma pasta `Builds/` na raiz do projeto serve, porque o git a ignora),
compila, instala e abre o jogo no headset.

**Instalando um APK que já foi gerado** (por exemplo, para levar o jogo para
outro headset):
```
adb install -r caminho/do/arquivo.apk
```
O `adb` vem junto com o Unity, em
`<pasta do Unity>/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb.exe`.
Também dá para usar o **Meta Quest Developer Hub** e arrastar o `.apk` para a
janela dele.

### 4. Abrir o jogo no headset
Depois do *Build And Run* o jogo abre sozinho. Para abrir de novo depois:
**Biblioteca** → filtro no canto superior → **Fontes desconhecidas**
(*Unknown Sources*) → **My test project** (nome atual do app em *Player
Settings > Product Name*).

### 5. Primeira execução
- Aceite a **permissão de microfone**. Sem ela, os suspeitos não ouvem nada.
- O headset precisa estar **conectado ao Wi-Fi**, porque o reconhecimento de voz
  usa o Wit.ai.
- Defina o limite do guardião (*Guardian*) e comece de pé.

---

## Como jogar (controles)

Os controles funcionam com os **controles** e também com **rastreamento das
mãos**.

| Ação | Controles | Mãos |
|---|---|---|
| Teleportar | Empurrar o analógico para frente, mirar e soltar | Gesto de teleporte do XRI |
| Agarrar objeto | Grip (botão lateral) | Pinça / fechar a mão |
| Abrir o menu | Botão **menu** do controle esquerdo | Gesto de menu da mão esquerda |
| Clicar na interface | Raio + gatilho | Raio + pinça |
| Falar com um suspeito | Entrar no círculo no chão em frente a ele e falar em inglês | igual |

**Caderno** (pegar da cintura com o grip):
| Ação | Como |
|---|---|
| Abrir / próxima página | Gatilho da mão que segura o caderno |
| Página anterior / fechar | B ou Y da mesma mão |
| Virar a página com a outra mão | Grip da outra mão na borda solta da página e puxar |
| Marcar uma caixa | Apontar o raio da outra mão e apertar o gatilho, ou tocar com o dedo / ponta do controle |
| Guardar | Soltar: o caderno volta para a cintura e fecha |

**Exemplos de perguntas para os suspeitos:** *"What is your name?"*, *"What is
your relationship with the victim?"*, *"Where were you last night?"*, *"Did you
see anyone?"*, *"What do you know about the tonic?"*.

---

## Estrutura do projeto

```
Assets/
├── Scenes/
│   ├── GameScene.unity              # cena do jogo (a única ativa no build)
│   └── HandsDemoScene.unity         # cena de testes de mãos, fora do build
├── Scripts/
│   ├── CharacterVoiceResponder.cs   # um suspeito: zona de conversa, perguntas → respostas + áudio
│   ├── CharacterSpeechBubble.cs     # balões "YOU" / resposta ao lado da cabeça
│   ├── ContinuousVoiceActivation.cs # mantém o microfone escutando o tempo todo
│   ├── VoiceCaptionHud.cs           # hoje só registra no log o que foi ouvido
│   ├── VoiceCommandBehaviour.cs     # classe base dos comandos de voz de uma frase
│   ├── SpokenText.cs                # utilitários para interpretar o texto transcrito
│   ├── BuiltinFont.cs               # fonte para a UI montada em tempo de execução
│   ├── AssemblyInfo.cs              # marca a assembly como Conduit-enabled (Voice SDK)
│   ├── CubeVoiceColorController.cs, CubeColor.cs, CubeSide.cs   # "Left Green" etc.
│   ├── FireballVoiceController.cs, Fireball.cs                  # "Fire Ball"
│   ├── StoneWallVoiceController.cs, StoneWall.cs                # "Stone Wall"
│   ├── Menu/
│   │   ├── GameMenu.cs              # menu principal (abre, segue o jogador, opções)
│   │   ├── InvestigationBoard.cs    # tela de acusação
│   │   ├── ConfirmDialog.cs         # confirmação YES/NO
│   │   ├── PlayerRigControls.cs     # volta ao início, altura do jogador
│   │   └── MenuUi.cs                # peças de UI compartilhadas
│   └── Notebook/
│       ├── InvestigationNotebook.cs # abrir, folhear e puxar as páginas
│       ├── NotebookCheckboxes.cs    # caixas de seleção das páginas
│       └── WaistHolsteredItem.cs    # prende o caderno na cintura
├── Editor/
│   ├── Quest3SBuildSetup.cs         # menu "Quest 3S Setup": configura Android/XR
│   ├── ItensImporter.cs             # menu "Tools > Itens": materiais e prefabs dos itens
│   └── PersonagensImporter.cs       # menu "Tools > Personagens": suspeitos
├── Audio/<Personagem>/              # falas gravadas de cada suspeito (N-nome.wav)
├── Personagens/                     # modelos Mixamo, animações (Idle, sentado) e prefabs
├── Itens/                           # pistas modeladas no Blender + prefabs
├── Resources/
│   └── tcc_cube_voice_control.asset # configuração do app Wit.ai (client token)
├── BK_AlchemistHouse/               # cenário (pack da Asset Store, com correções)
└── Polytope Studio/                 # pack de personagens/armas low poly
Packages/
└── com.meta.xr.sdk.voice/           # Meta Voice SDK embutido no repositório
```

A interface do jogo (menu, balões, caderno) é montada por código em tempo de
execução, com o `Text` legado do Unity. Não há Canvas pronto na cena para
editar.

### Como adicionar uma pergunta a um suspeito
1. Selecione o suspeito na `GameScene` e abra o componente
   **Character Voice Responder**.
2. Em **Questions**, adicione um item:
   - **Label**: nome da pergunta (só para organizar).
   - **Word Groups**: a frase precisa conter uma palavra de **cada** grupo.
     Dentro de um grupo, separe alternativas com `|` (ex.: `where`, `last|past`,
     `night|knight`).
   - **Answer**: o texto da resposta.
   - **Clip**: o `.wav` com a resposta gravada.
3. A primeira pergunta da lista que bater é a usada. Coloque as perguntas mais
   específicas primeiro.

---

## Wit.ai e tokens

Toda a configuração do Wit.ai está no repositório, para o projeto já abrir
funcionando depois do clone:

| Arquivo | Contém |
|---|---|
| `Assets/Resources/tcc_cube_voice_control.asset` | **client access token**, o usado pelo jogo, que vai dentro do APK de qualquer forma |
| `ProjectSettings/wit.config` | **server token**, que dá acesso de gerenciamento ao app no Wit.ai: treinar, exportar, apagar |
| `ProjectSettings/WitConfigExports/` | exports da configuração do app (3 zips pequenos) |

> ⚠️ **Por isso este repositório precisa continuar privado.** Se um dia ele for
> tornado público (por exemplo, ao publicar o TCC), gere tokens novos no painel
> do Wit.ai **antes**. Apagar os arquivos na hora não resolve, porque os tokens
> antigos ficam no histórico do git para sempre.

---

## O que é e o que não é versionado

**No repositório:** tudo que o jogo precisa, incluindo a cena, os scripts, os
áudios, os personagens, os itens, os packs `BK_AlchemistHouse` e
`Polytope Studio`, o Meta Voice SDK e as configurações do projeto.

**Fora do repositório**, de propósito:
- `Library/`, `Temp/`, `Logs/`, `UserSettings/` e `Builds/`, que o Unity gera
  sozinho.
- Cinco packs da Asset Store (~1,4 GB): *FANTASTIC - Dungeon Pack*, *Fantastic
  Dungeon Pack*, *Furniture*, *AlchemyLabProps* e *Multistory Dungeons 2*.
  **A `GameScene` não usa nenhum deles.** Só a `HandsDemoScene`, que é de teste
  e está fora do build, faz referência a eles. Para abrir essa cena sem objetos
  faltando, importe os packs pela Asset Store com a conta que tem as licenças,
  na **mesma versão**.
- As subpastas `SRP/` do Polytope Studio, que o jogo também não usa.
- Os arquivos-fonte do Blender e o roteiro do interrogatório
  (`HistoriaProjeto.txt`, `RespostasInterrogatorio.txt`), que ficam fora da
  pasta do projeto.

**Git LFS está desligado de propósito.** O `.gitattributes` (template da Unity)
mandaria todo binário para o LFS, o que estouraria a cota gratuita de 1 GB do
GitHub. O macro do topo virou `[attr]lfs -text`: os arquivos continuam marcados
como binários, para o git não corromper PNG e FBX convertendo fins de linha,
mas sem passar pelo LFS. Nenhum arquivo do projeto passa do limite de 100 MB do
GitHub.

---

## Correções feitas no pack BK_AlchemistHouse

O `BK_AlchemistHouse` é versionado justamente por causa destas correções, que
se perderiam se o pack fosse reimportado. **Não reimporte o pack por cima.** Se
isso acontecer, descarte as mudanças com:
```
git checkout -- "Assets/BK_AlchemistHouse"
```

**Collider do DragonSkull.** O prefab `Prefabs/Items/Organic/DragonSkull.prefab`
vinha sem collider. Com o Rigidbody que a cena adiciona, ele caía para sempre e
não dava para agarrar. Foi adicionado um `MeshCollider` **Convex** com o mesmo
mesh do MeshFilter, igual aos irmãos `Skull01b` e `Skull02`.

**Shader de refração → URP.** O shader `Custom/Refraction` do pack é do Built-in
Render Pipeline e usa `GrabPass{}`, que não existe no URP. Ele enchia o console
de erros `ShaderLab::GrabPasses::ApplyGrabPassMainThread can't be called from a
job thread!` e também não funciona no Vulkan/Android. Três materiais passaram a
usar `Universal Render Pipeline/Lit`:

| Material | Configuração no URP/Lit |
|---|---|
| `Textures/Furniture/Materials/GlassRefraction.mat` | Transparent, alpha 0.22, Smoothness 0.85, normal map mantido |
| `Textures/Items/Jar/Materials/Jar01.mat` | Opaque + Alpha Clipping 0.112, Metallic map mantido |
| `Textures/Items/Jar/Materials/LiquidJar.mat` | Transparent, cor âmbar alpha 0.53, Smoothness 0.95, Metallic 0.25 |

O vidro perde o efeito de refração, que o URP não suportava de qualquer forma.

---

## Ferramentas de Editor

| Menu | O que faz | Quando usar |
|---|---|---|
| **Quest 3S Setup > Configure Project for Quest 3S** | Aplica as configurações de Android/XR para o Quest 3S | Se o build para o Quest parar de funcionar por configuração |
| **Tools > Itens > Configurar itens do Blender** | Configura texturas, cria os materiais URP e gera os prefabs dos itens | Depois de trocar um modelo ou textura de item. ⚠️ Regrava os materiais e prefabs de **todos** os itens. Use *Tools > Itens > Configurar so o caderno* para mexer só no caderno |
| **Tools > Personagens > Configurar personagens** | Configura modelos, materiais, animações e prefabs dos suspeitos | Depois de trocar um modelo de personagem |

Ao trocar o FBX de um personagem e a escala ficar errada (personagem afundando
ou gigante), apague o `.meta` do FBX e deixe o Unity reimportar. O `.meta`
guarda o esqueleto da primeira importação.

---

## Problemas comuns

| Sintoma | Causa provável / solução |
|---|---|
| O headset não aparece em *Run Device* / `adb devices` vazio | Modo de Desenvolvedor desligado, pedido de depuração USB não aceito dentro do headset, ou cabo só de carga. No Windows, instale o driver *Oculus ADB* se precisar |
| `adb devices` mostra `unauthorized` | Coloque o headset e aceite o pedido de depuração USB |
| O personagem não responde | Confira se está **dentro do círculo** em frente a ele, se o headset tem **internet** e se a permissão de **microfone** foi aceita |
| Responde sempre "didn't understand" | A frase não bateu com nenhuma pergunta. Veja no balão "YOU" o que foi transcrito e ajuste os *Word Groups* |
| Objetos rosa / magenta | Material ainda no Built-in. Confira se o pipeline ativo é o URP (`Project Settings > Graphics`) |
| *Missing Prefab* na `HandsDemoScene` | Normal: faltam os packs que não são versionados. A `GameScene` não é afetada |
| Erros de compilação na primeira abertura | Espere o Package Manager terminar. Se persistirem, feche o Unity, apague a pasta `Library/` e abra de novo |
| Unity sobrescreveu uma mudança feita fora dele | Feche o Unity antes de editar `.unity`/`.prefab` por fora (script, git checkout etc.) |
