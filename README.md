# Vitrola

Aplicativo de Windows para o YouTube Music, em .NET MAUI, com controle por joystick, celular, teclado e mouse.

Não é um produto do YouTube/Google. O YouTube Music não tem interface de TV: o app usa o site de computador
e acrescenta a navegação por direcional e o controle remoto. Mudanças no site podem exigir ajustes em `Web/inject.js`.

## Usar

Requisitos: Windows 10/11, .NET 11 Runtime e WebView2 (já vem no Windows 11).

```powershell
dotnet publish -c Release -o publish
.\publish\Vitrola.exe                # em janela
.\publish\Vitrola.exe --tela-cheia
```

Para levar a outro PC, copie a pasta `publish` inteira. A música continua com a janela minimizada.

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
Se a página não abrir, o firewall está bloqueando: depois de publicar, execute `liberar-firewall.ps1` como administrador.

O endereço contém uma chave; quem a tiver, na mesma rede, controla o player. Para trocá-la, apague
`%LOCALAPPDATA%\Vitrola\remote-key` e reabra o app. A conexão é HTTP, sem criptografia: use em rede de confiança.

## Instalador

```powershell
powershell -ExecutionPolicy Bypass -File .\gerar-instalador.ps1
```

Gera `instalador\saida\Vitrola-<versão>-instalador.exe`, com o .NET embutido. A versão vem de `ApplicationDisplayVersion`
em `Vitrola.csproj`: aumente-a a cada entrega. Instalar por cima atualiza e mantém o login. Na primeira execução, o script
baixa o compilador do Inno Setup para `obj`, sem instalá-lo. O instalador não tem assinatura digital, então o Windows avisa ao abrir.

## Código

- `MainWindow.cs`: janela e ligação entre o player e o celular.
- `MusicView.cs` / `MusicViewHandler.cs`: WebView2, sites permitidos (YouTube Music e login do Google).
- `RemoteServer.cs` / `Web/remote.html`: controle remoto do celular (TCP 47322).
- `Web/inject.js`: navegação por direcional, controle, atalhos e painel de ajuda.

Login e cookies ficam em `%LOCALAPPDATA%\Vitrola`.

## Licença

[MIT](LICENSE). Vale para o código do Vitrola, não para o YouTube Music nem para o conteúdo exibido nele.
