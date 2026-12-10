# MiniWin

<img src="assets/miniwin-logo-256.png" width="96" alt="MiniWin">

[English](README.md) · **Português (Brasil)**

<a href="https://github.com/ElChefZ/MiniWin/releases/download/v0.24.0/MiniWin-Setup-0.24.0.exe"><img src="https://img.shields.io/badge/Baixar%20para%20Windows-MiniWin%200.24.0-2ea44f?style=for-the-badge" alt="Baixar o MiniWin 0.24.0 para Windows" height="40"></a>

<sub>Grátis · Windows 10 e 11 · menos de 1 MB · clique no botão verde e abra o arquivo baixado</sub>


Gerenciador de janelas lado a lado (*tiling*) para Windows 10/11 que reproduz o comportamento das janelas do **Omarchy 4.5** (Hyprland) — as janelas dividem a área de trabalho de forma dinâmica, sem sobreposição.

<img src="docs/images/panel.png" alt="Painel do MiniWin" width="660">

C# puro com Win32 (.NET Framework 4.8, sem dependências). Fica no ícone da bandeja.

**Novo na 0.23:** o botão de três traços abre um painel colado nele que dispensa a barra de tarefas: workspaces, uma fileira de apps fixados (arrastar para ordenar; aberto ganha um ponto), os ícones da bandeja do relógio, todos os apps em grade por categoria (`Win + Espaço`), volume, microfone, tela, rede, Bluetooth, bateria (notebook) ou resumo do hardware (PC de mesa), timer de foco, tarefas com alarme, notas, calendário, um botão só para bloquear/suspender/reiniciar/desligar, temas de vidro Liquid, Pearl e Frosted, além de Escuro e Automático e aviso de versão nova.

## Como rodar

Clique no botão verde **Baixar** no topo da página (ou [baixe o `MiniWin-Setup-0.24.0.exe` aqui](https://github.com/ElChefZ/MiniWin/releases/download/v0.24.0/MiniWin-Setup-0.24.0.exe)) e instale (sem admin; cria atalho no Menu Iniciar e, se quiser, na área de trabalho e iniciar com o Windows). Desinstale em *Configurações → Apps*. Prefere sem instalar? Baixe o `MiniWin.exe` portátil na mesma release. Não precisa instalar nada: ele usa o .NET Framework 4.8, que já vem no Windows 10/11.

Menu da bandeja: layout, pausar, atalhos, config, iniciar com o Windows, sair.

Sair (ou pausar) sempre traz de volta todas as janelas escondidas em outros workspaces. Se o app fechar de forma inesperada, ele as mostra de novo na próxima vez que abrir.

Config: `%APPDATA%\MiniWin\config.json` (criado na primeira execução). Depois de editar, use **Recarregar config** no menu da bandeja.

Para recompilar depois de mexer no código: instale o .NET SDK (`winget install Microsoft.DotNet.SDK.8`) e o NSIS (`winget install NSIS.NSIS`) e dê dois cliques no `build.bat`: ele gera o `MiniWin.exe`, o instalador e os SHA-256 de uma vez.

## O que foi copiado do Omarchy

Analisei `default/hypr/*.lua` e `bindings/tiling.lua` dentro da ISO `omarchy-4.5.0-x86` (airootfs → `/usr/share/omarchy`).

| Omarchy (Hyprland) | MiniWin |
|---|---|
| `layout = "dwindle"`, `force_split = 2`, `preserve_split = true` | Árvore binária: a janela nova divide a janela focada pelo lado maior e entra à direita/embaixo. A direção da divisão fica gravada. |
| `gaps_in = 5`, `gaps_out = 10`, `border_size = 2`, `rounding = 0` | Sem espaço entre as janelas (ajustável em `GapsIn`/`GapsOut`). Borda de 2 px desenhada por dentro da janela. Os cantos arredondados do Win11 são desligados. |
| Borda ativa com gradiente `33ccff → 00ff99` a 45°, inativa `595959` | Overlay com gradiente na janela ativa, só por 10 s depois de alternar janelas (`BorderSeconds`, 0 = sempre); cor nativa do DWM nas inativas (Win11). |
| Workspaces 1–10 **por monitor** | Iguais. Workspaces fora de vista são escondidos. |
| Layouts `dwindle`, `scrolling` (`column_width = 0.49`), `master` (`new_status = master`) e modo **floating** do workspace | Iguais; `Win+X` alterna entre eles. O layout de cada workspace é salvo. |
| Modo floating: janela a 64%×68% (máx. 1100×760), centralizada e em cascata (24 px) | Mesmo cálculo de `workspace-modes.lua`. |
| Scratchpad, console Quake (`special:qconsole`) e `hide_special_on_workspace_change` | Iguais (o console abre o Windows Terminal no topo da tela). |
| Grupos (abas) com groupbar de 22 px | Iguais, e dá para clicar na aba. |
| `suppress_event = maximize` | Janela lado a lado não maximiza: volta para o bloco dela. |
| `resize_on_border`, Win+arrastar (mover) / Win+botão direito (redimensionar) | Arrastar a borda redimensiona a divisão. Soltar sobre outra janela troca as duas; soltar em outro monitor move a janela para lá. |
| `focus_on_activate`, `warp_on_change_workspace` | Iguais (o cursor acompanha o foco). |

## Área total (como F11)

Por padrão o MiniWin usa a tela inteira: esconde a barra de tarefas do Windows e as janelas ocupam esse espaço também. `Win + Shift + F` liga e desliga (ou `"FullArea": false` no `config.json`). A barra volta ao pausar ou sair.

Com a barra escondida, o menu do MiniWin (pausar, config, sair) abre com o **botão direito no botão de três traços**. A tecla Windows continua abrindo o Menu Iniciar.

## Launcher (Win + Espaço)

Uma caixa pequena no meio da tela para abrir apps sem a barra de tarefas nem o Menu Iniciar: digite o nome e aperte `Enter`. Mostra os mesmos apps do Menu Iniciar (programas comuns e apps da Store), põe na frente os que você mais abre e ignora acentos. `↑` / `↓` escolhem, `Esc` ou um clique fora fecham. Se nada combinar, `Enter` executa o texto como comando (igual ao `Win + R`).

## Idiomas

Inglês, Português (Brasil) e Espanhol. Por padrão segue o idioma do Windows; para escolher, use **Idioma** no menu do MiniWin (botão direito no botão de três traços ou no ícone da bandeja) ou `"Language": "en" | "pt" | "es" | "auto"` no `config.json`.

## F11 dentro de uma janela

Apertar F11 no Explorador de Arquivos ou no navegador liga o modo tela cheia do próprio app, mas o MiniWin devolve a janela ao espaço dela no layout: o app fica "em tela cheia" só dentro do bloco.

## Dock

O MiniWin não mexe na dock (CleanWinVista). Esconder a dock de fora quebra o conteúdo dela (WinUI), então quem controla isso é a própria dock: nas configurações dela, visibilidade **Auto-ocultar** (some sempre e volta ao encostar o mouse na borda) ou **Inteligente**. O MiniWin só evita tratar a dock como uma janela do layout.

## Sempre dentro da área de trabalho

- Nenhuma janela passa da área de trabalho: blocos, flutuantes, scratchpad e console são sempre encaixados dentro dela, com o gap externo.
- **Padrão fixo de layout:** os espaços têm sempre o mesmo tamanho, não importa qual app esteja em cada um. Ao alternar, só as duas janelas trocam de lugar.
- Se um app não aceita encolher até o espaço dele (ex.: a tela "Who's using Chrome?"), aparece ali uma **miniatura ao vivo** da janela, inteira e sem cobrir as vizinhas. Clicar na miniatura, ou focar e usar Win + Tab, leva a janela para a área grande, onde ela volta a ser a janela real. A miniatura é só imagem: não dá para clicar dentro dela.
- Ao arrastar uma janela e soltar sobre outra: no meio, as duas trocam de lugar; perto de uma borda, ela encaixa daquele lado e as outras se reajustam.

## Atalhos (Win = tecla Windows)

Pensados para usar só a mão esquerda: polegar na tecla Windows e os dedos em Tab, Q W A S D, Z X C, F G T e 1–5.

O botão de atalhos (três traços) fica no canto extremo superior esquerdo da tela e abre um painel: relógio e data, workspaces 1–5 (clique para trocar), uma mini central de controle com ícones no lugar dos nomes (volume e microfone em barras, que também obedecem à roda do mouse; clique no ícone para deixar mudo; brilho só em notebook; saída de áudio; volume por app; resolução e taxa de atualização; Wi-Fi / Ethernet com IP e gateway; Bluetooth; layout de teclado; uso de CPU e memória; música tocando com anterior / tocar / próxima; calendário do mês (clique no relógio); timer de foco; tarefas e notas rápidas; perfil de energia Economia / Equilibrado / Desempenho; bateria ao lado da data), ícones de bloquear, suspender, reiniciar e desligar (os dois últimos perguntam antes) e, embaixo, esta lista. Clique para abrir; clique em qualquer lugar fora dela para fechar. Arraste o botão para mudar de lugar (a posição fica salva). Para escondê-lo: `"ShowShortcutMenu": false` no `config.json`.

| Atalho | Ação |
|---|---|
| Win + Tab | Alternar: a janela pequena focada troca com a grande; se o foco já está na grande, a pequena seguinte troca com ela (Shift inverte) |
| Win + Espaço | Todos os apps: grade com busca; Enter abre, botão direito fixa no painel |
| Win + W A S D | Focar a janela acima / à esquerda / abaixo / à direita |
| Win + Shift + W A S D | Mover a janela de lugar nessa direção |
| Win + Ctrl + W A S D | Redimensionar (A/D largura, W/S altura) |
| Win + Q | Fechar janela |
| Win + F | Tela cheia |
| Win + Shift + F | Área total: liga/desliga (como F11) |
| Win + T | Soltar / encaixar janela (flutuante) |
| Win + Z | Inverter a divisão |
| Win + X | Trocar o layout (dwindle → scrolling → master → floating) |
| Win + G | Agrupar em abas |
| Win + 1…5 | Ir ao workspace |
| Win + Shift + 1…5 | Levar a janela ao workspace |
| Win + C | Gaveta (scratchpad) |
| Win + ' | Terminal suspenso (tecla à esquerda do 1) |
| Win + arrastar / botão direito | Mover / redimensionar com o mouse |

Menos usados (fora do menu): Win+Shift+C e Win+Shift+' (mandar janela para a gaveta / terminal), Win+Alt+X (layout anterior), Win+Alt+F (maximizar com gaps), Win+Ctrl+F (tela cheia no bloco), Win+B (destacar no topo), Win+Shift+Z (minimizar), Win+Alt+Z (pseudo), Win+Enter (terminal), Win+Ctrl+Alt+Q (fechar todas), Win+Ctrl+Tab (último workspace), Win+roda (trocar workspace), Win+Alt+G / Win+Alt+Tab / Win+Alt+WASD (grupos), Win+Ctrl+Shift+WASD e Win+Shift+Alt+WASD (monitores), Win+setas (igual a WASD), Win+6…0.

Tudo pode ser trocado em `Bindings` no `config.json`; o campo `Menu` é o texto que aparece no menu (vazio = não aparece). Ao atualizar de uma versão antiga, os atalhos são trocados pelos novos e o arquivo anterior fica em `config.antigo.json`.

## Diferenças obrigatórias no Windows

- **Win+L** (bloquear) e **Ctrl+Alt+Del** não podem ser capturados por nenhum programa, então não são usados.
- Os atalhos com Win substituem os do Windows (Win+Tab, Win+D, Win+S, Win+Shift+S de captura de tela…). Win+E, Win+R e Win+V continuam do Windows. Pause o MiniWin pela bandeja para voltar a usar os outros.
- Janelas de apps rodando como administrador só são gerenciadas se o MiniWin também rodar como administrador.
- Janelas em workspaces fora de vista somem da barra de tarefas e do Alt+Tab, assim como no Hyprland.
- Não há animações (o Windows não deixa animar janelas de outros programas sem travar).

## Estrutura

```
src/Program.cs        loop de mensagens, hooks, bandeja
src/WindowManager.cs  workspaces, foco, eventos, comandos
src/Layouts.cs        dwindle / scrolling / master
src/Overlays.cs       borda em gradiente, barra de abas, OSD
src/MiniView.cs       miniatura ao vivo de janelas que não encolhem
src/Input.cs          atalhos globais (hook de teclado e mouse)
src/ShortcutMenu.cs   botão e lista de atalhos na tela
src/Config.cs         config.json + atalhos padrão
src/Json.cs, Compat.cs auxiliares para o .NET Framework
```

Feito por ElChefZ. Licença [MIT](LICENSE).

## Segurança e privacidade

- **Atalhos globais:** o MiniWin usa um hook de teclado/mouse do Windows só para reconhecer os atalhos configurados. Nenhuma tecla é gravada, salva ou enviada — o app usa a internet para duas coisas: uma vez por dia pergunta ao api.github.com qual é a última versão, para avisar quando houver uma nova (nada sobre você é enviado; desligue com `"CheckUpdates": false` no `config.json`); só se você clicar no ícone de atualização ele baixa o instalador da release deste repositório, confere o SHA-256 publicado pelo GitHub e instala, e o clima do painel, se você ligar: ele fica desligado até você clicar no ícone do clima; aí usa a localização do próprio Windows (ou a cidade que você digitar) e consulta o open-meteo.com (HTTPS, sem chave nem conta) a cada 30 minutos, enviando só as coordenadas arredondadas a duas casas; o log guarda só o nome do host. Para desligar, clique no ícone de novo e digite `off`. O resto do painel é local (mostra o IP e o gateway que o Windows já tem).
- **Sem admin:** roda com as permissões do seu usuário (`asInvoker`). Arquivos ficam só em `%APPDATA%\MiniWin`.
- **Ação `exec`:** atalhos com `"Action": "exec"` no `config.json` executam o comando que estiver escrito lá. Só edite com comandos em que você confia.
- **Launcher:** `launcher.json` guarda só quantas vezes você abriu cada app pelo launcher, para ordenar a lista. O que você digita nunca é salvo.
- **Wi-Fi:** a lista do painel pede ao serviço de Wi-Fi do próprio Windows para procurar, conectar e desconectar. A senha de uma rede nova vai direto para o Windows, que a guarda como sempre; o MiniWin não fica com cópia.
- **Log:** `log.txt` guarda só erros e nomes de processos (nunca títulos de janela ou teclas) e é limitado a ~1 MB.
- **Verificar o download:** confira o hash com `certutil -hashfile MiniWin.exe SHA256` e compare com o SHA-256 publicado na release.
