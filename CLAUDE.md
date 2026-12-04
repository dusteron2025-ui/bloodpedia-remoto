# Bloodpedia Remoto

Jogar **Bloodstone** (MMO de PC, cliente Qt de 32 bits) pelo celular Android: o PC transmite a tela do jogo por WebRTC e o celular mostra controles estilo MMO mobile por cima do vídeo. Protótipo para uso próprio, pensando em distribuir no futuro. Respostas e textos para o usuário em português do Brasil.

## Como as peças se ligam

- **`BloodpediaRemoto.exe`** (C#, `src/Remoto.cs` + `src/Barra.cs`, roda **como administrador** porque o jogo roda como admin). Servidor HTTP na porta **8787**:
  - entrega a página do celular (`web/celular.html`) e a página de transmissão (`web/host.html`, só para o próprio PC);
  - sinalização WebRTC: `/sinal` (POST) e `/eventos` (SSE). Só a conexão **mais nova** de cada lado recebe; a antiga recebe `{"tipo":"substituido"}` e para;
  - `/entrada`: aplica toques e teclas no jogo com `SendInput` (scan code; tecla segurada 45 ms);
  - `/barra`, `/recargas`, `/qtd`, `/magias`, `/ic/m<n>`, `/ic/i<id>`: leitura **somente leitura** da memória do jogo (barra de atalhos, recarga real das magias, quantidade de itens);
  - `/captura` (GET / POST `?modo=janela|tela`), `/parear`, `/diag`.
- **Transmissão**: o programa abre um Edge com perfil próprio (`%LOCALAPPDATA%\BloodpediaRemoto\navegador`) em `--app=/host`, que captura com `getDisplayMedia`:
  - modo **janela**: escolha automática da janela "BloodStone";
  - modo **tela**: Edge em `--lang=en-US`, escolhe "Entire screen". Assim aparecem as janelas separadas do jogo (bolsa, mapa, captcha). Os cliques passam a ser mapeados no monitor.
- **Qualidade**: o celular escolhe Rápida 540p60, Equilibrada 720p45 ou Nítida 1080p30. O host aplica no codificador (`scaleResolutionDownBy`, `maxBitrate`), sem recapturar.
- **Celular**: `web/celular.html` (embutida no exe).
  - Configuração salva em `localStorage` `bpr-cfg`.
  - O PIN muda a cada abertura do programa; o pareamento troca o PIN por uma chave fixa, guardada em `%LOCALAPPDATA%\BloodpediaRemoto\aparelhos.txt`.
- **App Android** (`android/`, Java, sem AndroidX): é só uma moldura WebView em tela cheia que abre `http://<IP do PC>:8787/?app=1`, com ponte JS `App` (vibrar, versão, atualizar, trocar PC).
  - **Mudanças só na página não precisam de APK novo**; basta trocar o exe do PC.
  - O APK sai por GitHub Actions ao enviar uma tag `vX.Y.Z` (`.github/workflows/apk.yml`), assinado com os secrets `CHAVE_B64`/`CHAVE_SENHA`.
  - Depois do build, `ferramentas/publicar-apk.ps1 vX.Y.Z` copia o APK para o repositório **público** `bloodpedia-remoto-app` (só instaláveis). O app 0.2.0+ procura atualização lá: ao abrir e a cada 6 h, mostra a faixa "Nova versão · Atualizar". A 0.1.0 ainda procura no repositório do código.
  - A chave fica em `%USERPROFILE%\.bloodpedia\` e **nunca** vai para o repositório.

## Bloodpedia Overlay (app do PC)

- `BloodpediaOverlay.exe` (`src/Overlay.cs` + `src/OverlayApp.cs`, reaproveita `src/Barra.cs` e `src/Efeitos.cs`). Roda como admin, igual ao jogo. Compilar com `compilar-overlay.cmd`.
- Cada grupo é uma janelinha em camadas (UpdateLayeredWindow), sempre por cima e sem roubar o foco. Os pixels transparentes deixam o clique passar para o jogo.
- **Magias**: escolhidas da barra real do jogo. O clique aperta a tecla do atalho no jogo. A recarga mostrada é a da memória, então só aparece quando o jogo usou a magia.
- **Buffs**: efeitos ativos com o tempo que falta em formato curto (`1h`, `5m`, `30s`). Nomes e ícones vêm de `web/efeitos.json` (fora do git), gerado com `node ferramentas/efeitos.js "<pasta Efeitos do jogo>"`.
- Visual igual ao do remoto (`src/OverlayTema.cs`): escuro com verde-limão, controles desenhados à mão (botões, seletores, cartões, grade de magias), menus escuros, confirmação própria.
- Organizar: ícone da bandeja › "Mover e organizar". Arrastar move, roda do mouse muda o tamanho, botão direito tem horizontal/vertical, fundo, separar magia e excluir.
- **Ferramenta de buffs** (`src/OverlayBuffs.cs`): o app aprende cada efeito novo do personagem (id, ícone palpite = mesmo número da lista, maior duração vista) em `config.efeitos`. A pessoa troca o ícone, marca buff (mostra) ou status (esconde) e salva. "Exportar lista" gera `DocumentosBloodpedia Overlayuffs <data>uffs.csv` + os ícones. Duração de 24h exatas no jogo = sem tempo. Cada buff tem uma classe (lista por classe na ferramenta; o overlay usa a da classe da barra escolhida). Salvar não fecha a ferramenta. Exportar gera um CSV por classe e um com todas.
- **Equipamento** (`src/Itens.cs`): grupo que mostra o amuleto e/ou o anel direito equipados com o tempo ou as cargas. Ícones de anéis e amuletos vêm de `web/itens.json` (pacote-itens inclui as categorias A e N). Ícone da bandeja › "Diagnóstico do equipamento" grava em `equipamento.txt` os itens do personagem e todos os atributos.
- **Presets**: a arrumação inteira (grupos, formato, posições e a barra do jogo) salva com um nome; carregar troca tudo de uma vez. Botão na configuração e submenu na bandeja.
- Configuração em `%LOCALAPPDATA%\BloodpediaOverlay\config.json`.
- Versão de teste: `-define:TESTE` com manifesto `asInvoker` mostra barra, recargas e buffs de mentira, sem o jogo.
- `node ferramentas/rtti.js "<client.exe>" [filtro]` lista as classes do jogo com o RVA da vtable (para achar os endereços de novo quando o jogo atualizar).

## Rotina de trabalho

- **Compilar**: `compilar.cmd`, ou o `csc` do .NET Framework 4 com os recursos de `web/`.
  - Versão de teste: `-define:TESTE` gera o `teste-remoto.exe`, com porta 8788, PIN 123456, só localhost e sem admin. Serve para testar a página no navegador do PC.
- **Trocar a versão em uso**: compilar como `BloodpediaRemoto-novo.exe` e rodar `trocar-versao.ps1` elevado. O usuário confirma o UAC. Pedidos de UAC às vezes chegam atrasados; o script é seguro para rodar sem versão nova.
- **Dados do jogo** (`web/magias.json`, `itens.json`, `icones-magias.json`; ficam fora do git). Recriar com:
  - `node ferramentas/ler-magias.js "<pasta do jogo>"`;
  - `node ferramentas/icones-magias.js "<pasta do jogo>"`;
  - `node ferramentas/pacote-itens.js "<hunt-analyzer\app>"`;
  - `node ferramentas/classes-magias.js "<wiki>\data\raw\cargo\Magias.json"`.
- **Diagnóstico** da conexão e da qualidade (o celular e o host escrevem): `%LOCALAPPDATA%\BloodpediaRemoto\diag.txt`.
- **Firewall**: só a rede do Tailscale (100.64.0.0/10) é liberada. O celular usa o IP do PC no Tailscale. Liberar a rede local seria decisão do usuário.

## Memória do jogo (cliente 1.49, RVA = relativo à base do client.exe, que muda com o ASLR)

- **Conjunto de atalhos**: shared_ptr com o bloco de controle na vtable base+0x291A90; o objeto fica no bloco +0xC.
- **Atalho**: base+0x291A7C; campos `[slot][magia][tecla Qt][0][item][(nível<<24)|mods][página]`.
- **Objeto da magia**: vtable base+0x294E6C.
  - +0x10 = id;
  - +0x40 = fim da recarga (u64, ms desde 1970);
  - +0x48 = recarga total em ms.
  - O jogo tem esse objeto para as 145 magias de todas as classes. A classe de cada magia vem da Wiki.
- **Quantidade de item**: tabela de tipos em base+0x3680C4; total em +0xA8.
- **Efeitos (buffs)**: personagem = [[base+0x3779C8]+0x1F4]; lista em +0x138. Condition: +0 id, +4 duração ms, +0x18 início (QElapsedTimer). 24h = sem tempo.
- **Item** (vtable base+0x27A624): +0x10 tipo, +0x14 quantidade, +0x18 mapa de atributos (nó: chave u8 +0x10, valor* +0x14). Cargas = atributo 0x08 (int); tempo = 0x69 (u64, fim em ms desde 1970; o servidor manda 0x48 = ms que faltam).
- **Equipamento**: shared_ptr<Item> no personagem a cada 8 bytes; amuleto +0x298, anel direito +0x2D8 (anel esquerdo +0x2C8).

## Ideias guardadas para depois (pedidas pelo usuário)

1. **Repositório do código privado** (aviso de atualização e repositório público dos instaláveis já feitos na 0.2.0).
   - Só **depois** que o usuário instalar a 0.2.0 ou mais nova, o repositório do código vira privado. Se fechar antes, a 0.1.0 perde as atualizações.
2. **Stream melhor.** Testar primeiro Sunshine (PC) + Moonlight (Play Store) no celular do usuário (aparelho de entrada). Se melhorar muito, criar um app próprio a partir do moonlight-android com os controles por cima. Atenção: é GPL, e distribuir para outras pessoas obriga a entregar o código.

## Cuidados

- **Leitura do jogo**: só leitura (`ReadProcessMemory`); nunca escrever no jogo.
- **Repositório**: sem dados pessoais (IP, e-mail, nome); não commitar chaves, exe nem dados extraídos.
- **Ações como administrador**: sempre pelo UAC, confirmado pelo usuário.
- **Commit e push**: neste repositório são permitidos. Autor local: `dusteron2025-ui`.
