# Alterações

## 1.2.0.15

Legacy para Jellyfin 10.10.7. Na LG, a emissão é identificada como fonte remota para o leitor HLS nativo. A playlist principal continua no Jellyfin e a televisão pede os segmentos diretamente à VPS, sem proxy de vídeo no Raspberry Pi. Validação na LG pendente.

## 1.2.0.14

Legacy para Jellyfin 10.10.7. Em televisores LG identificados pelo User-Agent, o plugin serve a playlist principal HLS localmente e aponta para a primeira variante autorizada da emissão FREE ou PRO. Sem transcodificação adicional. Registo HLS route=lg. Validação na televisão pendente.

## 1.2.0.13

Legacy para Jellyfin 10.10.7. No modo TV do Jellyfin Web, os cartões FREE e PRO apresentados como botões passam a pedir reprodução ao carregar em OK. A identificação dos canais também reconhece o nome acessível do cartão. Ajustes de compatibilidade das pré-visualizações com motores Web mais antigos. Validação numa LG real pendente.

## 1.2.0.12

Legacy experimental para Jellyfin 10.10.7. Na grelha da aplicação oficial Jellyfin para Android TV, FREE e PRO são apresentados como canais de TV para tentar iniciar a reprodução com OK. A consulta individual mantém o vídeo original. A alteração depende do comportamento da versão da app e aguarda validação numa televisão.

## 1.2.0.11

Legacy para Jellyfin 10.10.7. Na interface Web usada pelo Jellyfin Android em telemóveis e tablets, tocar na imagem ou no nome do FREE ou PRO pede a reprodução ao Jellyfin mesmo nos cartões sem botão Play separado. Mantém o leitor selecionado na aplicação. A alteração não abrange clientes com interface nativa própria.

## 1.2.0.10

Legacy para Jellyfin 10.10.7. No Jellyfin Web, clicar na imagem ou no nome de KPAX.TV FREE ou PRO aciona o botão de reprodução do próprio cartão, quando disponível. Assim evita-se abrir a ficha que podia apresentar um erro de fonte multimédia. A biblioteca e os outros controlos mantêm o comportamento habitual.

## 1.2.0.9

Legacy para Jellyfin 10.10.7 e .NET 8. O leitor integrado do Jellyfin Android recebe endereços HLS com o identificador do canal. O VLC recebe um bilhete de utilização única, válido durante 30 segundos, associado ao canal, à sessão e ao endereço de rede observado pelo servidor. O Web Player mantém o tratamento HLS da versão Legacy. A validação no Raspberry Pi está pendente.

## 1.2.0.6

Legacy experimental para testes no Jellyfin Android. O leitor integrado recebe uma lista HLS sem redirecionamento. Os pedidos de vídeo estático do leitor externo passam pelo mesmo controlo de acesso dos canais FREE e PRO. Validação nos dispositivos pendente.

## 1.2.0.5

Legacy experimental para Jellyfin 10.10.7 e .NET 8. Identificadores de fonte para FREE e PRO e ajustes à reprodução HLS. A validação no Raspberry Pi está pendente.

## 1.2.0.4

Melhorias na apresentação da biblioteca e dos canais no Jellyfin e Moonfin para Android, Android TV e Samsung Tizen. No Moonfin para Tizen, os posters mantêm-se na grelha e a pré-visualização do canal selecionado aparece à direita sobre um fundo escuro. O plugin também ajusta o estado de visualização dos canais em direto.

## 1.1.0.0

O atalho KPAX.TV — Discord acompanha o tema do perfil. A biblioteca tem uma nova imagem e permite escolher um cartão personalizado nas definições. O catálogo e as definições passam a apresentar a identidade visual KPAX.TV.

## 1.0.0.0

O atualizador interno apresenta o canal da instalação e consulta o catálogo estável nesta edição. Para migrar da beta, usa o catálogo do Jellyfin. Mantém a configuração e confirma a autorização após reiniciar.

## 0.16.0.0

Ativação guiada, retoma de pedidos e gestão de contas no painel de administração.
