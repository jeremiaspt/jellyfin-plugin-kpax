# Alterações

As versões disponíveis para instalação constam dos catálogos [estável](manifest.json) e [beta](manifest-beta.json). Uma entrada aqui pode corresponder a uma versão em preparação.

## 1.2.0.9

Jellyfin Android com VLC • O leitor externo recebe um bilhete temporário associado à sessão, ao canal e ao endereço de rede observado pelo servidor. O bilhete permite uma abertura em 30 segundos. A consulta HEAD não consome o bilhete. As permissões do canal voltam a ser verificadas ao abrir o vídeo. Mantêm-se os percursos do Integrated Player e do Web Player. Validação no VLC para Android pendente.

## 1.2.0.8

Jellyfin Android 2.7.3 • A lista HLS do leitor integrado inclui o identificador do canal nos endereços de vídeo. Para o leitor externo, o plugin permite ao Jellyfin escolher a fonte do canal e indica que está disponível por streaming direto. O Web Player mantém o percurso anterior. Os novos registos de diagnóstico indicam o canal e a etapa de reprodução sem expor credenciais. A reprodução em dispositivos Android aguarda confirmação.

## 1.2.0.7

Atualização do canal estável para Jellyfin 12.4. O leitor integrado do Jellyfin Android recebe a lista HLS sem redirecionamento. Os pedidos de vídeo estático do leitor externo passam pelo controlo de acesso dos canais FREE e PRO. A reprodução nos dois leitores ainda aguarda confirmação em dispositivos Android.

## 1.2.0.6

Beta para testes no Jellyfin Android. O leitor integrado recebe uma lista HLS sem redirecionamento. Os pedidos de vídeo estático do leitor externo passam pelo mesmo controlo de acesso dos canais FREE e PRO. Validação nos dispositivos pendente.

## 1.2.0.4

Melhorias na apresentação da biblioteca e dos canais no Jellyfin e Moonfin para Android, Android TV e Samsung Tizen. No Moonfin para Tizen, os posters mantêm-se na grelha e a pré-visualização do canal selecionado aparece à direita sobre um fundo escuro. O plugin também ajusta o estado de visualização dos canais em direto.

## 1.1.0.0

O atalho KPAX.TV — Discord acompanha o tema do perfil. A biblioteca tem uma nova imagem e permite escolher um cartão personalizado nas definições. O catálogo e as definições passam a apresentar a identidade visual KPAX.TV.

## 1.0.0.0

O atualizador interno apresenta o canal da instalação e consulta o catálogo estável nesta edição. Para migrar da beta, usa o catálogo do Jellyfin. Mantém a configuração e confirma a autorização após reiniciar.

## 0.16.0.0

Ativação guiada, retoma de pedidos e gestão de contas no painel de administração.
