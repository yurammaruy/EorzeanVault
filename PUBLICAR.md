# Como publicar

0. Faça **Pull** no repositório antes de copiar os arquivos.
1. Copie todo o conteúdo desta pasta por cima da pasta do repositório, incluindo `.github`.
2. Faça o commit e o push para a `main`.
3. Crie a tag `v0.1.2.0` nesse commit e envie:

       git tag v0.1.2.0
       git push origin v0.1.2.0

4. Aba **Actions**: espere ficar verde. O build cria `dist/latest.zip`, atualiza o `repo.json` e, com a tag, publica a release.
5. No jogo, reabra o `/xlplugins` e instale o **Eorzean Vault**.

O instalador sai do push para a `main`; a tag só acrescenta a release. Se o build ficar vermelho, mande um print da caixa **Annotations**.

Nas próximas versões, mude o `<Version>` em `src/EorzeanVault/EorzeanVault.csproj` e use a tag igual. Faça **Pull** antes, porque o build grava na `main`.

## Primeiro teste no jogo

- [ ] Os painéis aparecem com os ícones; o saddlebag do jogo abre junto e o painel dele se preenche
- [ ] Arrastar um item do inventário para o saddlebag e de volta
- [ ] Fechar o Vault fecha o saddlebag que ele abriu
- [ ] Relogar não zera o saddlebag salvo
- [ ] `/evault` abre a janela e os itens do inventário e da Armoury aparecem
- [ ] Abrir o saddlebag preenche o saddlebag
- [ ] Abrir um retainer preenche só ele; abrir um segundo não mistura os itens
- [ ] Na casa, abrir o Storeroom preenche o Storeroom
- [ ] Fechar e reabrir o jogo mantém os dados

### Movimentação (teste com itens baratos, nesta ordem)

- [ ] Inventário → Armoury e de volta, com um equipamento
- [ ] Inventário → saddlebag e de volta
- [ ] Inventário → retainer e retainer → inventário
- [ ] Com o saddlebag ou retainer fechado, a opção aparece desativada
- [ ] (Experimental) Ligar o Storeroom nas configurações e guardar uma decoração barata
