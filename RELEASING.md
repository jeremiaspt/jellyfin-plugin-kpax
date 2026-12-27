# Publicação no GitHub

O processo distribui o ZIP no repositório, atualiza um catálogo e cria a etiqueta Git da versão. O artefacto temporário de compilação do GitHub Actions serve apenas para testes.

## Preparação

1. Revê os ficheiros públicos, recursos e notas. Exclui dados pessoais, configurações locais, credenciais e endereços de serviços privados. Usa apenas exemplos fictícios.
2. Define uma versão inédita com quatro números em `KPAX.csproj`. Em `Management.cs`, define `Stable` como `true` para o canal estável ou `false` para a beta. Mantém o mesmo identificador de plugin. Confirma a compatibilidade com o Jellyfin 12.4 antes de publicar.
3. Acrescenta uma secção `## A.B.C.D` em `CHANGELOG.md` com até 1200 caracteres de notas públicas. Integra a revisão em `main` e confirma os testes.
4. Em **Actions → Check KPAX → Run workflow**, escolhe `main`, o canal e a versão exata. Deixa `publish` desmarcado. Revê a simulação, o conteúdo do ZIP e o funcionamento num servidor de teste. A opção `check` apenas valida e compila.

## Publicação

Repete a execução na mesma revisão com `publish` marcado. Apenas uma execução manual no ramo principal do repositório oficial pode publicar. A tarefa usa a credencial temporária do GitHub Actions com escrita no conteúdo. O ramo e as etiquetas têm de aceitar esta operação.

A tarefa guarda o pacote com o código correspondente, fixa o URL desse pacote à revisão, atualiza o índice SHA-256 e o catálogo escolhido, e envia os dois commits e a etiqueta numa operação atómica. O outro catálogo fica intacto. A verificação remota compara os bytes de cada pacote.

Confirma o catálogo publicado e executa `python3 test-catalog.py --remote`. Se a verificação remota falhar depois do envio, verifica o estado do ramo e da etiqueta antes de repetir. Uma atualização da cache pode demorar.

## Retirar uma versão

Se necessário, reverte o par de commits de distribuição numa nova revisão e volta a validar ambos os catálogos. Preserva a etiqueta e o código correspondente. A remoção do catálogo não reverte instalações existentes. Distribui a correção com uma versão superior.
