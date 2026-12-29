# KPAX.TV para Jellyfin

**[Versões e alterações](CHANGELOG.md)** · [Pacote e código correspondente](packages/README.md) · [GPLv3](LICENSE)

O plugin acrescenta os canais FREE e PRO ao Jellyfin. Cada servidor precisa de autorização e cada utilizador associa a sua própria conta Discord. Os canais disponíveis dependem dos cargos dessa conta.

## Legacy experimental · Jellyfin 10.10.7

Versão 1.2.0.13 para testes com .NET 8. Compilada com as bibliotecas do Jellyfin 10.10.7 para Linux ARMv7. A reprodução no Raspberry Pi ainda precisa de validação. Para servidores recentes consulta o [ramo principal](https://github.com/jeremiaspt/jellyfin-plugin-kpax/tree/main).

## Instalar

1. Confirma a versão 10.10.7 e guarda uma cópia da configuração.
2. Em **Plugins → Repositórios**, desativa outros catálogos KPAX.TV, incluindo forks. Mantém o plugin instalado.
3. Adiciona **KPAX.TV Legacy** com este endereço.

```text
https://raw.githubusercontent.com/jeremiaspt/jellyfin-plugin-kpax/legacy/manifest-legacy.json
```

4. Em **Plugins → Catálogo**, procura **KPAX.TV** e instala a versão **1.2.0.13**. Reinicia o Jellyfin sem reproduções ativas.
5. Confirma que o plugin está ativo e executa a tarefa agendada de atualização de canais. Se o servidor já estiver autorizado, testa primeiro no navegador e depois na televisão.

O atualizador interno do plugin está desativado. Usa este catálogo apenas com o Jellyfin 10.10.7. O Jellyfin interpreta a versão indicada como requisito mínimo.

## Autorizar o servidor

1. Pede os dados de ativação ao responsável da KPAX.TV por mensagem privada no Discord. Confirma a identidade de quem os envia.
2. Cola os dados completos no campo de ativação do painel e seleciona **Gerar código do servidor**.
3. Envia em privado ao responsável apenas o código temporário e o nome que identifica o servidor. O código é de utilização única e dura até dez minutos.
4. Mantém o painel aberto até à confirmação. Se o fechares, volta às definições e seleciona **Verificar estado**. Seleciona **Retomar pedido** para recuperar o pedido pendente ou gerar um código novo após a expiração.

Uma atualização normal preserva a autorização. Se o serviço estiver temporariamente indisponível, mantém a configuração e tenta novamente mais tarde.

## Associar contas

**Pelo administrador** — Seleciona **Consultar contas** para ver os utilizadores deste servidor ou pesquisa um nome. Gera um pedido para cada pessoa. Envia os códigos ao responsável em privado, identificando a conta Discord correspondente a cada um. Cada código dura cinco minutos. Confirma o resultado consultando as contas de novo.

**Pelo utilizador** — No Jellyfin Web, abre o perfil e seleciona **KPAX.TV — Discord**. Segue as instruções apresentadas. Se o Discord exigir permissões de administração, entrega o código em privado ao responsável.

Depois da associação, a mesma conta Jellyfin pode usar os restantes dispositivos. Para remover uma associação neste servidor, seleciona **Desassociar**. A conta Jellyfin e as associações noutros servidores são preservadas.

## Confirmar a reprodução

Entra com uma conta associada, atualiza a página e abre **KPAX.TV**. Escolhe um canal marcado **Em direto**. A mesma conta Discord pode ver FREE e PRO ao mesmo tempo. Ao abrir o mesmo canal noutro leitor Jellyfin, a nova transmissão substitui a anterior, mesmo entre servidores.

| Situação | O que fazer |
| --- | --- |
| O plugin não aparece no catálogo | Confirma o endereço do repositório e a compatibilidade da versão do Jellyfin. |
| A autorização não foi confirmada | Verifica o estado e confirma a aprovação com o responsável. Evita remover a configuração. |
| Não aparece a biblioteca | Confirma a associação e os cargos no Discord. Executa a tarefa agendada de atualização de canais e atualiza o Jellyfin Web. |
| O canal ainda não começou | Aguarda que apareça a indicação de direto. |
| A opção de associação não aparece na TV | Faz a associação no Jellyfin Web com a mesma conta. |
| A atualização pede um reinício | Reinicia o Jellyfin quando não houver reproduções ativas. |

### Imagem da biblioteca a partir da versão 1.1

Em **Plugins → KPAX.TV → Definições → Imagem da biblioteca**, escolhe uma imagem JPEG, PNG ou WebP até 4 MB, com um máximo de 4096 píxeis por lado e 12 megapíxeis. Confirma o recorte central em 16:9 e seleciona **Guardar imagem**. Recomendamos 1280 × 720 com o título já incluído. A imagem fica guardada neste servidor e é visível pelos utilizadores. Evita dados pessoais.

Com **Repor modo automático**, o Jellyfin Web volta a escolher o cartão conforme o tema, incluindo Jellyflix e Netflin. Atualiza as páginas já abertas noutros dispositivos. Aplicações nativas podem manter uma imagem em cache até à atualização dos metadados. Os posters de FREE e PRO ficam inalterados.

### Tracearr opcional

Ativa **Compatibilidade com Tracearr** apenas no servidor que pretendes monitorizar. A opção apresenta as sessões desse servidor como TV em direto. Não importa sessões antigas nem reproduções de outros servidores ou do site.

## Privacidade e suporte

Para gerir o acesso, o serviço recebe identificadores do servidor, da conta Jellyfin e, quando disponível, do dispositivo. A associação liga essa conta ao Discord. A reprodução pode comunicar a origem do leitor, incluindo o nome ou IP e a porta. Ao preparar a reprodução, o navegador pode estabelecer uma ligação ao fornecedor do canal em direto antes do clique.

Protege as configurações e as cópias de segurança. Ao pedir ajuda, indica a versão do Jellyfin, a versão do plugin, o tipo de dispositivo e o sintoma. **Nunca publiques dados de ativação, códigos, identificadores pessoais, endereços de reprodução, capturas não revistas ou registos completos.**

Para retirar o acesso de um servidor, combina a revogação com o responsável antes de remover a configuração local. Desinstala o plugin pelo painel e reinicia o Jellyfin.

## Compilação para programadores

Usa o SDK .NET 8 e a pasta das bibliotecas do Jellyfin Server 10.10.7 que contém Jellyfin.Api.dll.

```sh
dotnet build KPAX.csproj -c Release -p:JellyfinDir=/caminho/para/bibliotecas -p:DebugType=None
```

## Licenciamento

O código do plugin KPAX.TV é distribuído sob a [GNU General Public License, versão 3](LICENSE) (GPL-3.0-only), sem garantia, nos termos dessa licença. O código-fonte correspondente acompanha o pacote de cada versão publicada. A licença permite estudar, modificar e redistribuir o código nas condições indicadas.

A fonte Bebas Neue, © 2010 Dharma Type, mantém a sua [SIL Open Font License 1.1](OFL.txt). Os direitos de marcas e de conteúdos transmitidos pertencem aos respetivos titulares. A licença do plugin não concede acesso às transmissões.

## Pré-visualizações nas aplicações

Associa a conta no Jellyfin Web e usa a mesma conta na aplicação. A apresentação depende do cliente e das suas definições. No Moonfin para Samsung Tizen, mantém os fundos da biblioteca ativos para veres a pré-visualização à direita dos posters. A imagem acompanha o canal selecionado e pode demorar a atualizar.
