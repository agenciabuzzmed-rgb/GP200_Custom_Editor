# Porte para macOS (Apple Silicon)

Este documento explica, em linguagem simples, o que precisa mudar para o
GP200 Custom Editor funcionar em Macs com chip Apple (M1, M2, M3, M4…), sem
deixar de funcionar no Windows.

Nenhum código foi alterado para escrever este documento. Ele é só o mapa e o
plano.

---

## 1. Como o programa é montado hoje

O editor tem três partes:

| Parte | Onde fica | O que faz | Funciona no Mac hoje? |
|---|---|---|---|
| **Interface** (janelas, botões, knobs) | `Editor/Source/UI` (cerca de 3.500 linhas) | O que você vê e clica | ❌ Não. Usa **WPF**, que só existe no Windows. |
| **Lógica e conversa com a pedaleira** | `Editor/Source/Model`, `Transport`, `Services` | Lê/grava presets e manda comandos MIDI pelo USB | ⚠️ Quase toda a lógica funciona, mas a parte de MIDI usa **WinMM**, que só existe no Windows. |
| **Componentes nativos** (C++) | `Native/` | Conversão NAM→CLO e reamostragem de IR | ❌ Não. Os arquivos prontos são `.exe` e `.dll` de Windows, e o código usa funções do Windows. |

Uma comparação: o "motor" do carro (a lógica dos presets e do protocolo) serve
no Mac. Já o "painel" (WPF), a "fiação" (WinMM) e duas "peças compradas prontas"
(o `.exe` e o `.dll`) foram feitos só para o Windows e precisam ser trocados ou
refeitos.

---

## 2. Todos os pontos que dependem do Windows

### 2.1 Configuração do projeto e build

| Arquivo | O que tem de Windows |
|---|---|
| `Editor/Gp200.Replica.csproj` | `<TargetFramework>net10.0-windows</TargetFramework>`, `<UseWPF>true</UseWPF>` e `<OutputType>WinExe</OutputType>`. Isso diz ao .NET: "este app só roda no Windows e usa WPF". |
| `Editor/Gp200.Replica.csproj` | Copia `Data\r8brain-gp200.dll` (biblioteca do Windows). Os caminhos usam `\`, mas isso o .NET aceita em qualquer sistema. |
| `scripts/build-app.ps1` | Script em PowerShell. Fixa `$runtime='win-x64'`, procura `net(\d+)\.0-windows`, copia `dotnet.exe` e a pasta `Microsoft.WindowsDesktop.App` (o runtime do WPF), apaga `createdump.exe` e confere se `GP200 Replica.exe` foi gerado. |
| `scripts/build-native.ps1` | Script em PowerShell para compilar o C++ com MSVC. |
| `Native/CMakeLists.txt` | Recusa explicitamente qualquer coisa que não seja Windows: `if(NOT WIN32 OR NOT MSVC ...) message(FATAL_ERROR "Windows x64 and MSVC are required")`. Usa opções que só o compilador da Microsoft entende (`/W3`, `/EHsc`, `/utf-8`, `/fp:precise`, `/O2`, `/permissive-`) e `MSVC_RUNTIME_LIBRARY`. |
| `.github/workflows/build.yml` | Roda só em `windows-latest` e chama o `build-app.ps1`. |
| `docs/BUILD.md` | Instruções só para Windows x64. |

### 2.2 Interface gráfica (WPF)

WPF é a biblioteca de janelas da Microsoft e só existe no Windows. Ela aparece em
**29 arquivos**:

- Todos os 27 arquivos de `Editor/Source/UI/` (por exemplo `EditorWindow.cs`,
  `RotaryKnob.cs`, `EqGraph.cs`, `DrumGridWindow.cs`, `ChainControls.cs`…).
- `Editor/Source/Infrastructure/Program.cs`: cria `new Application()` do WPF e
  usa `[STAThread]`.
- `Editor/Source/Infrastructure/UiText.cs`: `using System.Windows`.
- `Editor/Source/Services/CompactDialogs.cs`: caixas de diálogo em WPF.
- `Editor/Source/Services/ParallelChainRibbon.cs`: desenha a faixa da cadeia
  paralela com WPF (`Brush`, `ColorConverter`, `FrameworkElementFactory`,
  `Binding`…). Apesar de estar em `Services`, é código de interface.

Detalhes específicos de WPF/Windows dentro da interface:

- `SystemParameters.WorkArea` (`EditorWindow.cs:102`) e
  `SystemParameters.MinimumHorizontalDragDistance` /
  `MinimumVerticalDragDistance` (`ChainDragFeedback.cs:34-35`): leem
  configurações da tela e do mouse do Windows.
- Fontes fixas do Windows: `"Segoe UI"` (2 lugares) e `"Consolas"` (1 lugar).
  Elas não existem no Mac. Lá, o sistema troca por outra fonte, e o texto pode
  mudar de tamanho e quebrar o layout.
- `LayoutTransform`/`ScaleTransform` para o zoom da janela.

### 2.3 `Microsoft.Win32`

Usado em 9 arquivos de interface para as janelas de **Abrir arquivo** e
**Salvar arquivo** (`OpenFileDialog`, `SaveFileDialog` e um `OpenFolderDialog` para escolher pasta):

`DeviceWindow.cs`, `HelpWindow.cs`, `Mx42NamWindow.cs`,
`SnapToneImportWindow.cs`, `Mx42Ui.cs`, `IrWindow.cs`, `EditorWindow.cs`,
`IrImportWindow.cs`, `EditorWorkspace.cs`.

O código **não** usa o Registro do Windows (`Registry`). Isso é bom.

### 2.4 MIDI pelo WinMM (a conversa com a pedaleira)

Toda a comunicação USB/MIDI passa por **um único arquivo**:
`Editor/Source/Transport/ReadOnlyMidi.cs` (240 linhas).

- Ele chama diretamente a biblioteca do Windows `winmm.dll` com `[DllImport]`:
  `midiInGetNumDevs`, `midiOutGetNumDevs`, `midiInGetDevCapsW`,
  `midiOutGetDevCapsW`, `midiInOpen`, `midiOutOpen`, `midiInPrepareHeader`,
  `midiInUnprepareHeader`, `midiInAddBuffer`, `midiInStart`, `midiInStop`,
  `midiInReset`, `midiInClose`, `midiOutPrepareHeader`,
  `midiOutUnprepareHeader`, `midiOutLongMsg`, `midiOutClose`.
- Ele monta estruturas de memória no formato do Windows (`InCaps`, `OutCaps`,
  `Header`) e recebe as respostas por *callback* do Windows.
- As portas são identificadas por **número** (`uint Id`), que é o jeito do
  Windows.
- A porta da pedaleira é encontrada pelo nome (`GP-200` / `GP 200`), e portas com
  `Subdevice` no nome são ignoradas. No Mac, o nome da porta pode ser diferente,
  e essa regra precisa ser testada com o aparelho.
- A mensagem de erro sugere fechar "o editor oficial e outros apps", porque no
  Windows só um programa pode usar a porta por vez. No Mac (CoreMIDI), vários
  programas podem usar a porta ao mesmo tempo, e o comportamento muda.

Os outros arquivos que mexem com MIDI (`DeviceMidi.cs`, `DeviceSession.cs`,
`LiveEditing.cs`, `BankService.cs`, etc.) só chamam o `ReadOnlyMidi`. Basta
trocar esse arquivo e o resto continua igual.

### 2.5 Componentes nativos `.exe` e `.dll`

| Componente | Usado por | Problema no Mac |
|---|---|---|
| `Editor/Data/r8brain-gp200.dll` | `Services/LegacyIrResampler.cs:13` carrega o arquivo com `NativeLibrary.Load` pelo nome fixo `r8brain-gp200.dll`. | No Mac, uma biblioteca tem outro formato e outra extensão (`.dylib`). O `.dll` não abre. |
| `Editor/Converter/GP200ConversionWorker.exe` | `Services/SnapToneLibrary.cs:34` executa o programa pelo nome fixo `GP200ConversionWorker.exe`. | No Mac, um programa não tem `.exe` e precisa ser compilado para Mac. |

Pontos de Windows dentro do **código C++** (`Native/`):

- `Native/Converter/worker.cpp`: `#include <windows.h>` e `int wmain(...)`
  (a porta de entrada de programas Windows com texto "largo"). No Mac, é
  `int main(...)`.
- `Native/Converter/upstream/src/common.cpp`: `#include <windows.h>`,
  `WideCharToMultiByte` e `MultiByteToWideChar` (conversão de texto),
  `GetModuleFileNameW` (descobrir onde o programa está), `FormatMessageW` e
  `LocalFree` (mensagens de erro) e `quoteWindowsArg` (aspas no estilo do
  Windows).
- O código usa `std::wstring` e `L"..."` em muitos lugares. No Windows esse texto
  ocupa 2 bytes por letra, e no Mac ocupa 4. Funciona, mas as conversões para
  UTF-8 precisam ser feitas de outro jeito.
- `Native/IR/native-ir/LegacyResampler.cpp`: `__declspec(dllexport)` e
  `__cdecl`, que são palavras do compilador da Microsoft para "exportar esta
  função da DLL". No Mac, usa-se `__attribute__((visibility("default")))`.

### 2.6 Caminhos e pastas

| Arquivo | O que faz | No Mac |
|---|---|---|
| `Infrastructure/AppPaths.cs` | Guarda dados em `LocalApplicationData/GP200 Replica` (backups, perfis, preferências). | Funciona: o .NET aponta para `~/Library/Application Support` em versões recentes (ou `~/.local/share` em versões antigas). É preciso **conferir** qual pasta o .NET 10 usa e se queremos essa. |
| `AppPaths.LegacyPreferences` | Lê preferências de dentro da pasta do programa (`AppContext.BaseDirectory`). | Dentro de um `.app` assinado, **não se pode gravar** na pasta do programa. Só pode ser usada para leitura. |
| `UI/HelpWindow.cs:20,23` | Pastas padrão em `Documentos/GP200 Replica/SnapTone Library` e `Documentos/GP200/firmware.bin`. | Funciona, mas o macOS pede permissão para acessar "Documentos". |
| `UI/HelpWindow.cs:45` | Recusa caminhos de rede do Windows (`\\servidor\...`). | Inofensivo no Mac. |
| `Services/LegacyIrResampler.cs`, `Services/SnapToneLibrary.cs` | Montam `AppContext.BaseDirectory/Data/...` e `/Converter/...`. | Dentro de um `.app`, esses arquivos normalmente ficam em `Contents/Resources` ou `Contents/MacOS`. É preciso decidir onde. |
| `Process.Start(... UseShellExecute=true)` em `HelpWindow.cs:88` e `SnapToneImportWindow.cs:32` | Abre uma pasta/arquivo no Explorer. | Em geral funciona no Mac (abre no Finder), mas precisa de teste. |

---

## 3. Plano em 4 etapas

A ideia é avançar aos poucos, sempre com o Windows funcionando ao fim de cada
etapa.

### Etapa 1 — Componentes nativos com clang

**Objetivo:** gerar, no Mac, versões próprias do conversor e do reamostrador.

O que será feito:

1. Ajustar o `Native/CMakeLists.txt` para aceitar **dois caminhos**: MSVC no
   Windows (como hoje) e clang no macOS (`arm64`), cada um com suas opções.
2. No C++, separar o código de Windows com `#ifdef _WIN32`:
   - `wmain` → `main` no Mac;
   - conversões de texto → versão portátil;
   - `GetModuleFileNameW` → `_NSGetExecutablePath` no Mac;
   - `__declspec(dllexport)` → `__attribute__((visibility("default")))`.
3. Gerar no Mac: `GP200ConversionWorker` (sem `.exe`) e
   `libr8brain-gp200.dylib`.
4. No C#, escolher o nome do arquivo conforme o sistema (`.exe` ou sem extensão;
   `.dll` ou `.dylib`).
5. Criar `scripts/build-native.sh` para o Mac.

**Riscos:**

- **O áudio sair diferente.** O `BUILD.md` já avisa que compiladores diferentes
  geram binários diferentes. O conversor faz muita conta com números decimais
  (rede neural NAM, FFT, filtros). Com clang/ARM, o resultado pode variar um
  pouco. É preciso comparar os `.clo` e as IRs geradas no Mac com as do Windows.
- **Bibliotecas de terceiros** (Eigen, NAMCore, r8brain) podem ter código
  otimizado só para x86 (SSE/AVX). No ARM, usam outro caminho (NEON ou código
  genérico), que pode ser mais lento ou dar resultados levemente diferentes.
- **Quebrar o Windows** ao mexer no CMake e no C++. Para evitar isso, toda
  mudança fica dentro de `#ifdef` e o build do Windows precisa continuar dando
  o mesmo resultado.
- **Licenças:** os binários novos precisam levar os mesmos avisos de licença
  (GPL, LGPL, MPL2) que já acompanham os de Windows.

### Etapa 2 — MIDI com DryWetMIDI

**Objetivo:** trocar o WinMM por uma biblioteca que funcione no Windows e no Mac.

[DryWetMIDI](https://github.com/melanchall/drywetmidi) é uma biblioteca .NET
gratuita que usa o WinMM no Windows e o CoreMIDI no Mac, com o mesmo código.

O que será feito:

1. Adicionar o pacote NuGet `Melanchall.DryWetMidi`. Hoje o projeto não usa
   nenhum pacote NuGet, então o `BUILD.md` precisa ser atualizado.
2. Reescrever **somente** as partes de baixo nível do
   `Transport/ReadOnlyMidi.cs`: listar portas, abrir, enviar SysEx, receber SysEx
   e fechar. A lógica de alto nível (regras de segurança, `Gate`, verificações,
   `ResolveActivePosition`) fica como está.
3. Trocar a identificação de portas por número (`uint Id`) pelo **nome** da porta,
   ou criar uma camada que faça a tradução.
4. Testar a regra de nome `GP-200` com a pedaleira ligada ao Mac.

**Riscos:**

- **Esta é a etapa mais perigosa para o aparelho.** O editor grava presets,
  cenas e modelos NAM. Se uma mensagem SysEx chegar cortada, atrasada ou
  dividida em pedaços diferentes, a gravação pode falhar no meio. O
  `LIMITATIONS.md` lembra que gravações em várias posições **não são
  atômicas** e que não há desfazer automático.
  → Testar primeiro **só leitura**. Só depois testar gravações, sempre com
  backup.
- **SysEx grande:** o CoreMIDI entrega mensagens longas em pedaços. É preciso
  conferir se a biblioteca junta tudo corretamente antes de entregar ao editor.
- **Nome da porta diferente** no Mac. A pedaleira pode aparecer como, por exemplo,
  "GP-200 Port 1", e a regra atual pode não reconhecê-la ou reconhecer duas
  portas.
- **Uso compartilhado:** no Mac, outro programa (por exemplo, o editor oficial)
  pode estar usando a mesma porta ao mesmo tempo, sem dar erro. As respostas
  podem se misturar.
- **Mudança de comportamento no Windows:** mesmo usando WinMM por baixo, a
  biblioteca usa buffers e tempos próprios. O Windows precisa ser testado de
  novo com o aparelho real.
- **Dependência externa nova:** é preciso fixar a versão do pacote e conferir a
  licença (DryWetMIDI usa MIT, que é compatível com GPL-3.0).

### 3.1 Como a etapa 2 ficou

- `Transport/IMidiTransport.cs`: a interface `IMidiTransport` (listar portas de entrada e
  saída com número e nome, abrir um par entrada/saída) e `IMidiConnection` (enviar um SysEx
  e esperar a confirmação do driver, fechar e devolver erros de limpeza). Os dados recebidos
  chegam por callback. `MidiTransports.Current` escolhe a implementação:
  `OperatingSystem.IsWindows()` → WinMM, `IsMacOS()` → CoreMIDI.
- `Transport/WinMmMidiTransport.cs`: o código WinMM que estava em `ReadOnlyMidi.cs`,
  **movido sem mudanças** (mesmas chamadas, mesma ordem, 32 buffers de 16384 bytes, 3 s para
  o driver confirmar o envio, mesma limpeza e "quarentena").
- `Transport/CoreMidiTransport.cs`: novo, com DryWetMIDI 8.0.3. Abre a porta pelo número e
  confere o nome (se a lista mudou, recusa sem enviar nada). Entrega só SysEx completos
  (`WaitForCompleteSysExEvent` + `SysExAssembler`, que junta pedaços). Espera até 3 s pelo
  aviso de "enviado" da biblioteca.
- `Transport/MidiFraming.cs`: `SysExAssembler`, a escolha de porta (`GP-200`) e
  `CompletedMessages`, movidos de `ReadOnlyMidi.cs` sem mudança para o MidiProbe usar.
- `ReadOnlyMidi.cs` ficou com toda a lógica de alto nível igual: `Gate`, `OperationGate`
  (em `DeviceMidi`), pausas de 5 ms e 1000 ms entre quadros, timeouts, sem reenvio.
- `Tools/MidiProbe` + `scripts/midiprobe.sh`: teste só de leitura (veja `docs/BUILD.md`).

Diferença conhecida: no Mac, o "enviado" da biblioteca quer dizer "entregue ao CoreMIDI",
não "saiu pelo cabo" como no WinMM. As pausas de 5 ms/1000 ms continuam valendo. Isso
precisa ser observado nos testes de gravação, que ficam para depois.

### 3.2 Como a etapa 3a ficou

Decisão: manter as **duas interfaces por um tempo**. O projeto WPF (`Editor/`) continua sendo o
build do Windows, sem mudança de comportamento. O projeto novo `Editor.Avalonia/` (net10.0,
Avalonia 11.3.23, tema Fluent escuro) roda no Mac e também compila no Windows.

- **Lógica compartilhada sem cópia:** `Editor.Avalonia/Gp200.Replica.Avalonia.csproj` inclui por
  link (`Compile Include ... Link=`) todo `Model/`, `Services/`, `Transport/` e `Infrastructure/`
  de `Editor/Source` (menos o `Program.cs` do WPF), além de `UI/ChainFxWindow.cs` e
  `UI/CtrlAssignmentView.cs`, que não têm interface. Os arquivos de `Data/` e `Converter/` também
  vêm por link.
- **Arrumação no WPF (só mover, nenhuma linha de lógica mudou, conferido com `diff`):**
  `LibraryEntry` saiu de `EditorWindow.cs` para `Model/LibraryEntry.cs`; `AppPreferences` saiu de
  `HelpWindow.cs` para `Infrastructure/AppPreferences.cs`; `UiDialogs` saiu de `UiText.cs` para
  `UI/UiDialogs.cs`; `CompactDialogs.cs` e `ParallelChainRibbon.cs` foram de `Services/` para `UI/`
  (eram pedaços da janela principal). Assim `Model/Services/Transport/Infrastructure` não usam mais WPF.
- **`IDialogService`** (`Infrastructure/IDialogService.cs`): diálogo de mensagem neutro
  (OK / OK-Cancelar / Sim-Não / Sim-Não-Cancelar). Fechar sem escolher devolve a opção segura
  (Cancelar ou Não), como o MessageBox do Windows. Implementações: `WpfDialogService`
  (`Editor/Source/UI`) e `AvaloniaDialogService` (`Editor.Avalonia/Source/UI`).
- **Portados para Avalonia** (`Editor.Avalonia/Source`): `Program.cs`, `EditorWindow.cs`,
  `EditorWorkspace.cs`, `ModernWorkspace.cs`, `MidiPortsPanel.cs` e as partes da janela principal
  que ficam em outros arquivos (`ChainControls`, `WorkspaceControls`, `Mx42Ui`, `SceneToolbar`,
  `ChainDragFeedback`, `ParallelChainRibbon`, `PresetRenameWindow`, `SavePresetAsWindow`,
  `RotaryKnob`, `EffectArtwork`, `CompactDialogs`). A lógica é a mesma, linha a linha.
- **Diferenças inevitáveis:**
  - No Avalonia os diálogos não bloqueiam; o código espera a resposta (`await`). Onde a operação
    continua depois do diálogo, ela confere de novo se outra operação começou (`liveBusy` etc.)
    e, no Importar, só libera a trava se foi ela que a pegou.
  - Fechar a janela com alterações: cancela, pergunta e fecha de novo se a resposta for Sim.
  - Arrastar blocos/SEND/RETURN/Split da cadeia: no WPF é o drag-and-drop do Windows; no Avalonia
    é captura do mouse dentro da janela. O documento só é editado uma vez, ao soltar, como antes.
  - Abrir/Salvar arquivo usam o `StorageProvider` do Avalonia (`UI/FileDialogs.cs`).
  - Tamanho da tela (`SystemParameters.WorkArea`) vem de `Screens`; fonte do sistema no lugar de
    "Segoe UI"; zoom da interface com `LayoutTransformControl`.
  - O painel de efeito era um `TabControl` com uma única aba escondida; virou um `ContentControl`.
  - Os construtores `General/Expressions/Controls/Comparison/Info` do WPF não eram usados e não
    foram portados.
- **Ainda "em construção"** (abrem uma janela de aviso que não fala com a pedaleira): Load IR,
  Load SnapTone, Load NAM, Settings (já mostra o painel de portas MIDI portado) e Patch Setting.
- **Etapa 3b — RotaryKnob (2026-12-13):** `Editor.Avalonia/Source/UI/RotaryKnob.cs` tem o mesmo
  desenho, a mesma faixa de valores e a mesma conta de arrastar do WPF (vertical + 25% do
  horizontal), roda do mouse e teclado. Novidade: propriedade `DefaultValue`; com ela definida,
  o duplo clique volta ao padrão. Na janela principal o duplo clique no cartão do parâmetro já
  restaurava o padrão do catálogo (`Catalog.DefaultValue`) e continua mandando, então o
  comportamento não mudou. O knob já aparece nos painéis de efeito da janela principal.
- **Etapa 3b — EqGraph (2026-12-13):** `Editor.Avalonia/Source/UI/EqGraph.cs` tem o mesmo desenho
  (grade 20 Hz–20 kHz, ±20 dB, curva, 6 pontos LC/1–4/HC), a mesma faixa e a mesma regra de
  arrastar do WPF (envia só ao soltar; clique sem mover desfaz). O original **não tem duplo clique**
  nem valor padrão, então não foi inventado um. Ele só existe na aba "Global EQ" da janela Settings,
  que ainda não foi portada; por isso entrou no botão **Settings** via `EqPanel.cs` (botão "Leer
  GP-200" + gráfico). A gravação usa o mesmo `DeviceSettings.ApplyAsync` do WPF (lê antes, grava,
  lê depois e confere; sem repetição automática). Ainda sem teste de gravação no Mac.
- **Como abrir no Mac:** `./scripts/run-avalonia.sh` (restaura do nuget.org, compila em
  `artifacts/avalonia/` e abre). O Avalonia inclui no build um pacote de telemetria
  (`Avalonia.BuildServices`); o script desliga com `AVALONIA_TELEMETRY_OPTOUT=1`.
- **Teste em 2026-12-13 (Mac, pedaleira ligada, firmware **Stock**):** o app abriu, conectou sozinho,
  leu o preset ativo e os 256 presets e mostrou cadeia, knobs, lista e informações. Nenhuma edição
  ou gravação foi feita no teste.

### 3.3 Lista de arquivos de `Editor/Source/UI` e versão Avalonia (2026-12-14)

Comparação feita lendo `Editor/Source/UI` e `Editor.Avalonia`. "Funcionando" quer dizer que
compila e já aparece no app do Mac; só a conexão, a leitura e o EQ foram testados com a pedaleira.

| Arquivo (WPF) | Versão Avalonia | O que falta |
|---|---|---|
| `EditorWindow.cs` | sim | Botões que abrem janelas ainda não portadas; edição ao vivo e gravações sem teste no Mac |
| `EditorWorkspace.cs` | sim | Nada conhecido (Patch Setting abre a janela real) |
| `ModernWorkspace.cs` | sim | Nada conhecido (Load SnapTone abre a janela real) |
| `ChainControls.cs` | sim | Nada conhecido |
| `ChainDragFeedback.cs` | sim | Arrastar usa captura do mouse (não o drag-and-drop do Windows); falta testar com o mouse no Mac |
| `ParallelChainRibbon.cs` | sim | Nada conhecido |
| `SceneToolbar.cs` | sim (3c: conferido, já estava portado) | Falta testar cenas com o Custom |
| `WorkspaceControls.cs` | sim | Nada conhecido |
| `Mx42Ui.cs` | sim | Conferido na 3c: já portado; NAM e Drums abrem as janelas reais |
| `RotaryKnob.cs` | sim | Nada conhecido |
| `EqGraph.cs` | sim | Só aparece em `EqPanel.cs` (botão Settings); falta testar gravação no Mac |
| `EffectArtwork.cs` | sim | Nada conhecido |
| `PresetRenameWindow.cs` | sim (3c: conferido, já portado) | Falta testar |
| `SavePresetAsWindow.cs` | sim (3c: conferido, já portado) | Falta testar |
| `CompactDialogs.cs` | sim | Nada conhecido |
| `MidiPortsPanel.cs` | sim | Nada conhecido |
| `ChainFxWindow.cs` | sim (arquivo compartilhado, sem interface) | Nada |
| `CtrlAssignmentView.cs` | sim (arquivo compartilhado, sem interface) | Nada |
| `UiDialogs.cs` + `WpfDialogService.cs` | trocados por `AvaloniaDialogService.cs` | Nada |
| `SettingsWindow.cs` | **sim** (2026-12-14, etapa 3c): todas as abas | Compila; falta testar no Mac. "Pattern grid" abre a janela real |
| `DeviceProfilePanel.cs` | **sim** (2026-12-14): aba "Device profile" no botão Settings | Compila; falta testar no Mac (ver abaixo) |
| `SceneFootswitchSettings.cs` | **sim** (2026-12-14, etapa 3c): aba Footswitch do Settings | Compila; falta testar (inclui "Reset template", que grava na pedaleira) |
| `PatchSettingsWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar no Mac (edição ao vivo grava na pedaleira) |
| `DeviceWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar. Só envia leituras. Abre em Settings › aba Help |
| `IrWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar no Mac (importar/renomear/apagar IR grava na pedaleira) |
| `IrImportWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar; depende do `libr8brain-gp200.dylib` para reamostrar WAV |
| `SnapToneImportWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar (Load grava na pedaleira; Convert only não); usa o `GP200ConversionWorker` do Mac |
| `Mx42NamWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar; precisa do firmware Custom (e o Load só liga com a proteção de recuperação do firmware R2) |
| `DrumGridWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar; precisa do firmware Custom. Botão "Pattern grid" no Settings › Ritmos |
| `HelpWindow.cs` | **sim** (2026-12-14, etapa 3c) | Compila; falta testar. Abre em Settings › aba Help |

**Settings → Device profile no Mac: portado em 2026-12-14** (`Editor.Avalonia/Source/UI/DeviceProfilePanel.cs`,
aba dentro do botão Settings, ao lado de MIDI e Global EQ). Mesmo comportamento do WPF: mostra
"Stock" e "Custom", grava `DeviceProfile` nas preferências (Custom vira `MX42`), limpa
`NeedsProfileSelection` e avisa "reinicie o editor para conectar". Não reconecta nem fala com a
pedaleira; a troca só vale depois de reiniciar. Compila sem avisos; ainda não foi aberto no Mac.

**Etapa 3c (2026-12-14) — Settings completo e pastas do Mac.**

- `SettingsWindow.cs` e `SceneFootswitchSettings.cs` portados para `Editor.Avalonia/Source/UI`
  (mesma lógica, mesmas abas: General, Footswitch, EXP / Footswitch, Global EQ, MIDI, Release
  Notes, Ritmos, Lista MIDI, Device profile, MIDI ports, Language). As gravações continuam usando
  `DeviceSettings.ApplyAsync` (lê, grava, lê de volta e confere; sem repetição automática) e a
  janela continua bloqueando o fechamento enquanto há leitura/gravação em andamento.
  Diferenças: a tabela da "Lista MIDI" é uma grade simples (o `DataGrid` não vem no Avalonia base);
  o diálogo "Reset template" é assíncrono; o botão "Pattern grid" abre o aviso "em construção".
  O botão "Setting › EXP del preset" fecha o Settings e abre o Patch Setting.
- `PatchSettingsWindow.cs` portado (abas CTRL, EXP, Quick Access e FX Loop; mesma lógica). Toda
  alteração passa pelo mesmo `Edit` da janela principal, então a verificação da edição ao vivo e
  o `OperationGate` seguem iguais. Diferenças: o menu de destino é um `ContextMenu` do Avalonia
  aberto no botão; o relógio de 1 s é o `DispatcherTimer` do Avalonia; a janela agora é aguardada
  com `await ShowDialog`. O botão Patch Setting da janela principal e o botão "Setting › EXP del
  preset" do Settings abrem a janela real. A função de captura `PreviewPages` (só para screenshots
  do WPF) não foi portada.
- `SavePresetAsWindow.cs` e `PresetRenameWindow.cs` já estavam portados na 3a; foram só conferidos.
- `IrWindow.cs`, `IrImportWindow.cs` e `Mx42NamWindow.cs` portados (mesma lógica). Escolher o WAV
  (IR) e o `.nam` usa o `StorageProvider` via `FileDialogs`. Envio, confirmação por releitura do
  catálogo, backup e cópia de recuperação do NAM continuam nos serviços compartilhados
  (`IrService`, `Mx42NamService`), sem mudança. Confirmações viraram `await` (Substituir/Eliminar
  IR, Load/Rename NAM). Os botões **Load IR** e **Load NAM** da janela principal abrem as janelas
  reais. `IrImportWindow.Preview` (captura de tela do WPF) não foi portado.
- `EqPanel.cs` foi removido: o gráfico de EQ agora vem da aba Global EQ do Settings completo.
- `DeviceProfilePanel.cs` e `SceneToolbar.cs` já estavam portados na 3b; foram só conferidos.
- Abrir/Salvar arquivo: nenhuma janela desta etapa usa arquivos; o `FileDialogs.cs`
  (`StorageProvider`) continua sendo o ponto de uso das outras janelas.
- `AppPaths.cs` (compartilhado com o WPF): no Mac, dados ficam em
  `~/Library/Application Support/GP200 Custom Editor` (Preferences, Backups, Evidence, Profiles).
  No Windows nada mudou (`%LocalAppData%\GP200 Replica`). Se as preferências novas ainda não
  existirem, o app copia as da pasta antiga `GP200 Replica` dos testes anteriores (a antiga **não**
  é apagada nem alterada). Backups e Evidence antigos ficam lá; não foram movidos.

**Etapa 3c, parte 2 (2026-12-14) — SnapTone, Drum grid, Help e Device.**

- `SnapToneImportWindow`, `DrumGridWindow`, `HelpWindow` e `DeviceWindow` portados para
  `Editor.Avalonia/Source/UI` (mesma lógica). `WorkspaceControls.cs` e `Mx42Ui.cs` já estavam
  portados; foram só conferidos. `AppPaths.cs` já guardava tudo em
  `~/Library/Application Support/GP200 Custom Editor` (feito antes); nada a mudar.
- Arquivos: todos os seletores usam o `StorageProvider` (`FileDialogs.cs`); a pasta da biblioteca
  SnapTone usa o seletor de pasta do Avalonia.
- `DrumGridWindow`: a pergunta "Guardar banco" é exigida de forma síncrona pelo serviço
  `DrumLive.WriteBank` (que segura o `OperationGate`; o serviço não foi mexido). No Avalonia o
  diálogo aparece normal e um laço interno do Dispatcher espera a resposta. Fechar com padrões não
  guardados e encurtar o padrão agora são `await` (depois do diálogo confere de novo se nada mudou).
- `HelpWindow` e `DeviceWindow` não têm botão no WPF. No Mac abrem em Settings › aba **Help**.
- Não portado: `SnapToneImportWindow.Preview` (captura de tela do WPF).
- Compila sem avisos. Nenhum teste com a pedaleira ainda.

### Etapa 3 — Interface com Avalonia

**Objetivo:** refazer as janelas com [Avalonia](https://avaloniaui.net/), uma
biblioteca parecida com o WPF que roda em Windows, macOS e Linux.

O que será feito:

1. Mudar o projeto de `net10.0-windows` + WPF para `net10.0` + Avalonia.
2. Converter os 27 arquivos de `UI/`, mais `Program.cs`, `UiText.cs`,
   `CompactDialogs.cs` e `ParallelChainRibbon.cs`. As interfaces aqui são criadas
   **em código C#** (não em XAML), então a conversão é feita arquivo por arquivo,
   trocando as classes do WPF pelas equivalentes do Avalonia.
3. Trocar `OpenFileDialog`/`SaveFileDialog`/`OpenFolderDialog` (`Microsoft.Win32`) pelo
   `StorageProvider` do Avalonia.
4. Trocar `SystemParameters` por equivalentes do Avalonia (tamanho da tela e
   distância mínima de arraste).
5. Trocar as fontes fixas (`Segoe UI`, `Consolas`) por uma lista que funcione nos
   dois sistemas, ou incluir uma fonte livre no programa.
6. Opcional e recomendado: separar `ParallelChainRibbon.cs` em "lógica" e
   "desenho", porque hoje ele mistura os dois.

**Riscos:**

- **É a maior etapa** (cerca de 3.500 linhas de interface). Avalonia é parecido
  com WPF, mas **não é igual**: `FrameworkElementFactory`, `LayoutTransform`,
  alguns `Binding`, eventos de arraste (drag & drop) e desenho customizado
  (`EqGraph`, `RotaryKnob`, `ChainDragFeedback`) mudam bastante.
- **Diferenças visuais:** fontes, espaçamentos e escala de tela (Retina) podem
  deixar a janela diferente do original. É preciso comparar com capturas de tela
  do Windows.
- **Threads:** o WPF usa `Dispatcher` e `[STAThread]`, e o Avalonia usa
  `Dispatcher.UIThread`. Erros aqui fazem o programa travar ou fechar quando
  chega uma resposta MIDI.
- **O Windows também muda:** depois desta etapa, o Windows passa a usar Avalonia
  em vez de WPF. A aparência no Windows pode mudar um pouco, e o
  `build-app.ps1` precisa deixar de copiar o `Microsoft.WindowsDesktop.App`.
  Alternativa: manter as duas interfaces por um tempo, mas isso dobra o
  trabalho.
- **Regras de segurança da interface:** botões que ficam desabilitados durante
  operações (`OperationGate`), confirmações e avisos precisam continuar
  funcionando exatamente igual, porque protegem a pedaleira.

### Etapa 4 — Empacotar o `.app`

**Objetivo:** entregar um `GP200 Custom Editor.app` que se abre com dois cliques.

O que será feito:

1. Publicar com `dotnet publish -r osx-arm64 --self-contained`, para que o usuário
   não precise instalar .NET.
2. Montar a estrutura do `.app`:
   ```
   GP200 Custom Editor.app/
     Contents/
       Info.plist          (nome, versão, ícone, idioma)
       MacOS/              (programa, worker, .dylib)
       Resources/          (Data/, Converter/, ícone .icns)
   ```
3. Ajustar o código para achar `Data/` e `Converter/` dentro do `.app`.
4. Garantir que nada seja gravado dentro do `.app`. Preferências, backups e a
   biblioteca SnapTone ficam em `~/Library/Application Support/GP200 Replica` ou
   em `Documentos`.
5. **Assinar** (`codesign`) e, se houver conta de desenvolvedor Apple,
   **notarizar**. Sem isso, o macOS diz que "o app está danificado" ou "não pode
   ser aberto".
6. Gerar um `.dmg` ou `.zip` e criar `scripts/build-mac.sh`.
7. Adicionar ao GitHub Actions um job em `macos-latest` (que já é Apple Silicon),
   sem remover o job de Windows.

**Riscos:**

- **Gatekeeper:** sem assinatura e notarização (que exigem a conta paga da Apple,
  US$ 99/ano), o usuário precisa liberar o app manualmente em *Ajustes do
  Sistema → Privacidade e Segurança*. Para muita gente, parece defeito.
- **Assinatura de todos os binários:** o `GP200ConversionWorker` e a `.dylib`
  dentro do `.app` também precisam ser assinados, senão o macOS os bloqueia.
- **Gravar na pasta do app** (o `LegacyPreferences` atual) faz o app falhar ou
  invalida a assinatura.
- **Permissões:** acessar `Documentos` faz o macOS mostrar um pedido de
  permissão. Com *sandbox* (exigido para a App Store), o acesso a MIDI e a
  pastas fica ainda mais restrito. A recomendação é não usar sandbox nem App
  Store, e distribuir pelo GitHub.
- **Só Apple Silicon:** com `osx-arm64`, Macs Intel ficam de fora. Um pacote
  "universal" é possível, mas dobra o trabalho do nativo e do build.
- **Tamanho:** um app self-contained com Avalonia fica com dezenas de MB. Isso é
  aceitável, mas vale registrar.

---

## 4. Cuidados gerais (todas as etapas)

- **Não alterar** protocolo, bytes, firmware, DSP nem algoritmos de áudio. O
  porte troca só a "casca" (sistema, janelas, MIDI, empacotamento).
- Depois de **cada** etapa, o Windows deve compilar e funcionar como antes.
- Testes com a pedaleira real: primeiro só leitura, depois edição ao vivo e por
  último gravações, **sempre com backup**.
- Manter a mesma licença (GPL-3.0-only) e atualizar `THIRD_PARTY_NOTICES.md` com
  DryWetMIDI e Avalonia.

---

## 4.1 Firmware da pedaleira de teste (agora Custom)

**Atualização em 2026-12-14:** a pedaleira usada nos testes no Mac agora está com o
firmware **Custom (MX42)**. **Daqui em diante, todos os testes no Mac usam o perfil
Custom.** Os testes ainda não foram refeitos com o Custom: a leitura de 2026-12-13
(seção 3.2) foi feita com Stock e precisa ser repetida.

**Situação em 2026-12-13 (histórico):** a pedaleira estava com o firmware **Stock**
(o oficial) e o Custom ainda não estava instalado.

Com Stock (como era no teste de 2026-12-13), o `Mx42Integration` não encontra o firmware Custom e todas as funções
marcadas por `Supports(Mx42Capability…)` ficam desligadas. Isso é o comportamento
esperado, não um defeito do porte. Funciona e já pode ser testado no Mac com Stock:
conexão, leitura de identidade/estado, leitura dos 256 presets, preset atual, cadeia
e knobs, edição ao vivo comum e Settings (EQ global).

**Agora que o Custom está instalado, estas funções já podem ser testadas no Mac:**

| Função (capacidade MX42) | O que é |
|---|---|
| Detecção do Custom (`Mx42Integration`, `DeviceSession`) | reconhecer o firmware, ler capacidades e tamanho de bloco |
| `SceneSnapshot`, `SceneRestore`, `SceneBase` | capturar, recuperar e gravar cenas |
| `NamUpload`, `NamNames`, `NamRecovery` | enviar modelos NAM, listar nomes, recuperar (janela NAM) |
| `Chain`, `BranchPan`, `CoherentActive` | cadeia paralela e pan dos ramos no modo Custom |
| `PresetAdmission` e `Mx42PresetTransactions` | gravação de presets na biblioteca |
| `CabMap` | mapa de cabines/IR |
| `DrumBank`, `DrumLive` | bateria (Drums) |
| `UniversalSlotSix`, `SlotElevenParameter12` | slots e parâmetros extras do Custom |
| SnapTone / conversão de IR no fluxo Custom | depende dos recursos acima e do conversor nativo (etapa 1) |

Quando o Custom estiver instalado: repetir primeiro a leitura (só leitura), depois
edição ao vivo e por último gravações, **sempre com backup**, e atualizar esta seção
e a tabela da seção 5.

---

## 5. Status das etapas

| # | Etapa | Status |
|---|---|---|
| 1 | Nativo com clang (`GP200ConversionWorker` + `libr8brain-gp200.dylib` para osx-arm64) | concluída: compila e gera os 2 arquivos arm64 (`scripts/build-native-macos.sh`). Falta testar uma conversão real e confirmar que o `.csproj` copia os arquivos (só compila no Mac após a etapa 3) |
| 2 | MIDI com DryWetMIDI (substituir WinMM em `ReadOnlyMidi.cs`) | código pronto (ver 3.1). Autoteste no Mac passou (SysEx de até 16 KB idênticos byte a byte por porta virtual CoreMIDI). A pedaleira aparece no Mac como `GP-200` e a regra de nome a reconhece. Leitura real com a pedaleira no Mac passou em 2026-12-13 (identidade, estado e preset atual montados sem erro, 6 a 12 ms por resposta). Falta: testar de novo no Windows com o aparelho; edição ao vivo e gravações só depois (etapa 3 e com backup) |
| 3 | Interface com Avalonia (substituir WPF e `Microsoft.Win32`) | 3a concluída (ver 3.2): projeto `Editor.Avalonia` compila sem avisos no Mac, abre, conecta e lê a pedaleira. WPF continua compilando igual. Falta (3b): portar as outras janelas (IR, SnapTone, NAM, Settings, Patch Setting, Help, Drums…), testar edição ao vivo e gravações no Mac (com backup), conferir o visual com o Windows |
| 4 | Empacotar o `.app` (osx-arm64, assinatura, build e CI para Mac) | `scripts/build-app-macos.sh` pronto (2026-12-14): gera `artifacts/GP200 Custom Editor.app` e `.zip` (autossuficiente, `Data/` e `Converter/` em `Contents/MacOS`, ícone original gerado por `scripts/make-icon-macos.swift`, assinatura ad-hoc). O app abre e cria a janela. Falta: notarização (precisa de conta Apple Developer; sem ela o Gatekeeper recusa — abrir com botão direito › Abrir), job no GitHub Actions em `macos-latest`, testar em outro Mac |
