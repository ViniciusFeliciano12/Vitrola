# Vitrola

Aplicativo de Windows para o YouTube Music, em .NET MAUI, com controle por joystick, celular, teclado e mouse.

Não é um produto do YouTube/Google. O YouTube Music não tem interface de TV: o app usa o site de computador
e acrescenta a navegação por direcional e o controle remoto. Mudanças no site podem exigir ajustes em `Web/inject.js`.

## Instalar

Requer Windows 10 (1809 ou mais novo) ou 11, de 64 bits.

1. Abra o [release mais recente](https://github.com/ViniciusFeliciano12/Vitrola/releases/latest) e baixe o `Vitrola-<versão>-instalador.exe`.
2. Execute-o. O instalador não tem assinatura digital: se o Windows avisar, clique em **Mais informações** e **Executar assim mesmo**.
3. Mantenha marcada a opção do celular, se quiser usá-lo como controle remoto. Só ela pede permissão de administrador, uma vez,
   para criar uma regra no firewall; o Vitrola em si é instalado só para o seu usuário.

Não é preciso instalar mais nada: o .NET vem junto e o WebView2 é baixado se faltar. As próximas versões chegam pela
[atualização automática](#atualização-automática).

## Usar

Abra o Vitrola pelo menu Iniciar. Para começar em tela cheia, acrescente `--tela-cheia` ao destino do atalho.

Fechar a janela não encerra o app: ele fica no ícone ao lado do relógio, com a música e o celular funcionando.
Clique no ícone para reabrir a janela; com o botão direito há tocar/pausar, próxima, anterior e **Sair**.

| Ação | Controle (Xbox / PlayStation) | Teclado |
|---|---|---|
| Navegar | Direcional ou analógico esquerdo | Setas |
| Tocar / abrir | A / X | Enter |
| Voltar | B / Círculo | Esc ou Backspace |
| Pausar / tocar | X / Quadrado | Espaço |
| Opções do item | Y / Triângulo | |
| Anterior, próxima | LB, RB / L1, R1 | K, J |
| Voltar, avançar 10 s | Analógico direito | |
| Volume do Windows | LT, RT / L2, R2 | |
| Tela cheia | View / Share | F11 |
| Ajuda e QR code | Start / Options | F1 |

O controle só age com a janela do Vitrola em primeiro plano. O mouse funciona como no site.

## Celular

Aperte F1 (ou clique em **Controles**) e aponte a câmera do celular para o QR code, na mesma rede. Não precisa instalar nada.
Se a página não abrir, o firewall está bloqueando: execute o instalador de novo com a opção do celular marcada.

O endereço contém uma chave; quem a tiver, na mesma rede, controla o player. Para trocá-la, apague
`%LOCALAPPDATA%\Vitrola\remote-key` e reabra o app. A conexão é HTTP, sem criptografia: use em rede de confiança.

## Desenvolver

Requer o SDK do .NET 11 com a carga de trabalho `maui-windows`.

```powershell
dotnet publish -c Release -o publish
.\publish\Vitrola.exe
```

Para usar o celular com essa cópia, execute `liberar-firewall.ps1` como administrador depois de publicar.

### Gerar o instalador

```powershell
powershell -ExecutionPolicy Bypass -File .\gerar-instalador.ps1
```

Gera `instalador\saida\Vitrola-<versão>-instalador.exe`, com o .NET embutido. A versão vem de `ApplicationDisplayVersion`
em `Vitrola.csproj`: aumente-a a cada entrega. Instalar por cima atualiza e mantém o login. Na primeira execução, o script
baixa o compilador do Inno Setup para `obj`, sem instalá-lo.

## Atualização automática

Ao abrir, o launcher consulta o release mais recente do GitHub. Se for mais novo, baixa o instalador, confere o SHA-256
publicado pelo GitHub, instala em segundo plano, com o progresso na própria tela de abertura, e reabre o app. Sem internet, ou com **Agora não**,
abre a versão instalada. Só a versão instalada se atualiza, não a pasta `publish`. A verificação acontece apenas quando o
app é aberto: se ele já está ao lado do relógio, use **Sair** e abra de novo.

Para publicar uma versão:

1. Aumente `ApplicationDisplayVersion` em `Vitrola.csproj` e execute `gerar-instalador.ps1`.
2. No GitHub, crie um release com a tag `v<versão>` (por exemplo, `v0.2.0`), que não seja rascunho nem pré-lançamento.
3. Anexe o `Vitrola-<versão>-instalador.exe`, sem mudar o nome.

## Código

- `LauncherWindow.cs` / `Updater.cs`: tela inicial e atualização pelo GitHub.
- `Instance.cs`: sinais trocados com o instalador durante a atualização.
- `MainWindow.cs`: janela e ligação entre o player e o celular.
- `TrayIcon.cs`: ícone ao lado do relógio.
- `AudioIdentity.cs` / `MediaCard.cs`: nome e ícone no mixer de volume; cartão e teclas de mídia do Windows.
- `MusicView.cs` / `MusicViewHandler.cs`: WebView2, sites permitidos (YouTube Music e login do Google).
- `RemoteServer.cs` / `Web/remote.html`: controle remoto do celular (TCP 47322).
- `Web/inject.js`: navegação por direcional, controle, atalhos e painel de ajuda.

Login e cookies ficam em `%LOCALAPPDATA%\Vitrola`.

## Licença

[MIT](LICENSE). Vale para o código do Vitrola, não para o YouTube Music nem para o conteúdo exibido nele.
