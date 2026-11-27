# Bloodpedia Remoto

Protótipo para jogar **Bloodstone** pelo celular Android, com o jogo rodando no PC.

- **PC** (`src/`, `web/`): programa que transmite a janela do jogo por WebRTC, recebe toques e teclas e aplica só na janela do Bloodstone. Lê (somente leitura) a barra de atalhos e o tempo de recarga das magias para montar os botões do celular.
- **Android** (`android/`): app em tela cheia que abre os controles servidos pelo PC, lembra o PC pareado e se atualiza pelas Releases deste repositório.

## Instalar o app
Baixe o `.apk` da [Release mais nova](../../releases/latest) e instale (o Android pede para permitir instalar de fora da Play Store). Depois, **⚙ › Atualizar app** baixa as versões novas.

## Publicar uma versão nova do app
```
git tag v0.1.1
git push origin v0.1.1
```
O GitHub Actions compila, assina e cria a Release com o APK. Notas opcionais em `android/notas/v0.1.1.md`.

A chave de assinatura fica fora do repositório (segredos `CHAVE_B64` e `CHAVE_SENHA`).
