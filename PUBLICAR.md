# Como publicar

1. No GitHub Desktop: **Fetch origin** e **Pull origin**.
2. Copie todo o conteúdo desta pasta por cima da pasta do repositório, incluindo `.github`.
3. Faça o commit e **Push origin**.
4. Aba **Actions**: espere ficar verde. O build cria `dist/latest.zip`, atualiza o `repo.json` e cria sozinho a tag e a release.
5. No jogo, reabra o `/xlplugins` e atualize o **Eorzean Vault**.

**Não crie tags à mão.** Nas próximas versões, mude só o `<Version>` em `src/EorzeanVault/EorzeanVault.csproj`.

## Primeiro teste no jogo

- [ ] Ao abrir o `/evault`, a janela do saddlebag não aparece, mas o painel se preenche
- [ ] Arrastar um item para o saddlebag funciona com ele escondido
- [ ] Depois de fechar o Vault, abrir o saddlebag pelo jogo mostra a janela normalmente
- [ ] Ao chamar um retainer com o Vault aberto, a aba "Retainers e casa" vem para a frente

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

## Teste no jogo da 0.2.0.0

1. Visual: janela azul estilo jogo, contador por aba e total no topo.
2. Saddlebag do chocobo: não deve aparecer ao abrir o Vault.
3. Botão direito num item da bolsa: menu do jogo com 4 opções de marca; o Vault some enquanto o menu está aberto.
4. Marcar lixo um item barato, clicar *Excluir lixo*, conferir a lista e confirmar.
5. Marcar vender, falar com um NPC comerciante: janela de oferta; confirmar com 1 item barato primeiro.
6. Marcar Seals uma peça verde, abrir Entrega Especializada; conferir antes de confirmar.
7. Extrair: item com 100% de spiritbond marcado, botão *Extrair matéria*.
8. Se algo falhar, mande o `/xllog`.
