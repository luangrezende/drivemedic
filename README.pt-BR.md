# <img src="docs/images/logo.png" alt="" width="40" align="top"> Overtune

[English](README.md)

Descobre o que há de errado com um PC Windows, deixa ele mais rápido e cuida dos discos. Toda mudança pode ser
desfeita, e nada é apagado sem a sua confirmação.

<p align="center">
  <a href="https://github.com/luangrezende/overtune/releases/latest/download/Overtune-win-x64.zip"><img src="https://img.shields.io/badge/Baixar_para_Windows-C8102E?style=for-the-badge&logo=windows&logoColor=white" alt="Baixar para Windows" height="48"></a>
  <a href="../../releases/latest"><img src="https://img.shields.io/github/v/release/luangrezende/overtune?style=for-the-badge&label=vers%C3%A3o&color=1f1f1f" alt="Última versão" height="48"></a>
</p>

![Overtune: resumo, diagnóstico, monitor, saúde dos discos, teste de velocidade, análise de limpeza revisada pela IA local, mapa de espaço, otimização, ajustes do Windows e remoção de apps](docs/images/demo.gif)

## Início rápido

Descompacte o `Overtune-win-x64.zip` em qualquer pasta e abra o `Overtune.exe`. Windows 10 ou 11, 64 bits; não precisa
instalar mais nada. Rode como administrador para ver a saúde dos discos completa e usar as limpezas do sistema. Em
português do Brasil e inglês.

## O que ele faz

- **Resumo**: processador, memória e disco agora, e o que precisa de atenção primeiro.
- **Diagnóstico**: telas azuis, travamentos, erros de hardware e de disco e outros problemas que o Windows registrou nos
  últimos 30 dias, cada um com o que fazer.
- **Monitor**: uso de processador, memória e disco ao vivo, e o programa por trás de cada pico.
- **Discos**: saúde (S.M.A.R.T.), teste de velocidade, firmware, limpeza, otimização e mapa de espaço.
- **Otimizações**: cerca de 50 ajustes de desempenho, jogos e privacidade, um botão cada, com predefinições.
- **Atualizações**: atualiza seus programas pelo winget.
- **Remover apps**: remove os apps pré-instalados que a maioria nunca usa.
- **IA local**: um modelo que roda no PC ([Ollama](https://ollama.com)) revisa a limpeza e resume o diagnóstico. Ele vê
  só nomes, tamanhos e datas dos arquivos; nada sai do PC.
- **Modo portátil**: roda a partir de um pendrive no PC do cliente sem instalar nada
  ([como](docs/user-guide.pt-BR.md#modo-portátil-pendrive)).

| Resumo | Diagnóstico | Monitor |
|---|---|---|
| ![Resumo](docs/images/dashboard.png) | ![Diagnóstico](docs/images/diagnostics.png) | ![Monitor](docs/images/monitor.png) |
| **Limpeza** | **Otimizações** | **Atualizações** |
| ![Limpeza](docs/images/cleanup.png) | ![Otimizações](docs/images/tweaks.png) | ![Atualizações](docs/images/updates.png) |

As imagens mostram a interface em inglês; em Configurações > Idioma ela muda para português.

## Segurança

- A análise nunca apaga nada. Seus arquivos vão para a Lixeira por padrão, ou para uma quarentena que dá para desfazer.
- Windows, Arquivos de Programas, as pastas do seu perfil, perfis de navegador e repositórios de código são protegidos.
- Os ajustes guardam os valores anteriores e, como administrador, criam um ponto de restauração antes. O Defender, o
  Windows Update e as mitigações de segurança do processador nunca são mexidos.
- Firmware só é atualizado pelo app oficial do fabricante.

## Linha de comando

O `otune.exe` vem no mesmo zip (use `--lang pt-BR` para a saída em português):

```
otune diagnose          problemas que o Windows registrou
otune scan              acha o que pode ser limpo (não apaga nada)
otune apply             limpa o que a análise marcou
otune health            saúde de cada disco
otune help              todo o resto
```

## Mais

- [Guia do usuário](docs/user-guide.pt-BR.md): cada página em detalhe, a IA e onde ficam os dados.
- [Linha de comando](docs/cli.md) (em inglês): todos os comandos e opções.
- [Desenvolvimento](docs/development.md) (em inglês): compilar o código (`run.cmd`, SDK do .NET 10), testes,
  arquitetura e versões.

## Licença

[MIT](LICENSE)
