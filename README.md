<p align="center"><img src="images/banner.png" alt="Eorzean Vault" width="100%"></p>

# Eorzean Vault

**Português** · [English](README.en.md) · [日本語](README.ja.md) · [Deutsch](README.de.md) · [Français](README.fr.md)

Todos os seus inventários do FFXIV em um único cofre.

## O que faz

- Um painel para cada armazenamento, com ícone próprio, todos visíveis ao mesmo tempo
- **Arraste** um item de um painel para outro para transferir
- Aba principal com o que abre em qualquer lugar; retainers e Storeroom em uma segunda aba
- Abre o saddlebag do jogo escondido junto com o Vault (pode desativar)
- Pesquisa, filtro por categoria e por armazenamento, ordenação
- Mostra onde cada item está e quanto você tem no total
- Interface em português (padrão), inglês, japonês, alemão e francês

> O Eorzean Vault **não aumenta** o limite de espaço do jogo. Ele interliga os seus inventários: você vê tudo junto e move itens entre eles.

## Armazenamentos suportados

| Armazenamento | Como é lido |
|---|---|
| Inventário do personagem | Automático |
| Armoury Chest | Automático |
| Chocobo Saddlebag | Ao abrir o saddlebag |
| Premium Saddlebag | Com a assinatura, ao abrir o saddlebag |
| Inventário do retainer | Ao abrir o inventário de cada retainer |
| Housing Storeroom | Ao abrir o Storeroom na casa |

O que já foi lido fica salvo no seu computador, então continua visível com o retainer ou a casa fechados.

## Mover itens

Clique em um item, escolha a pilha e o destino. Cada clique move **uma pilha**; não há fila nem movimentação automática.

| De | Para |
|---|---|
| Inventário | Armoury (equipamentos), saddlebags, retainer aberto, Storeroom (decorações) |
| Armoury Chest | Inventário, saddlebags, retainer aberto |
| Saddlebags | Inventário, Armoury |
| Retainer | Inventário (o jogo pode enviar equipamento para a Armoury) |
| Storeroom | Inventário |

Saddlebag, retainer e Storeroom precisam estar abertos no jogo. O Storeroom aceita apenas decorações, é **experimental** e vem desligado (ative nas configurações).

## Instalação

1. No jogo, digite `/xlsettings` e abra a aba **Experimental**
2. Em **Custom Plugin Repositories**, cole o endereço abaixo, clique no **+** e salve
3. Digite `/xlplugins`, procure **Eorzean Vault** e instale

```
https://raw.githubusercontent.com/yurammaruy/EorzeanVault/main/repo.json
```

## Uso

`/evault` abre o cofre. `/evault poção` abre já pesquisando.

## Aviso

Plugins de terceiros não são autorizados pelos Termos de Uso da Square Enix. Use por sua conta e risco. FINAL FANTASY XIV © SQUARE ENIX. Projeto de fã, sem vínculo com a Square Enix.

## Marcadores e ações em lote

- **Botão direito** no item abre o menu do próprio jogo, com as opções extras: *vender*, *vender por Seals*, *lixo* e *extrair matéria*. Cada marca põe um ícone no item (moeda dourada, moeda azul, lixeira, gema).
- **Vender / Seals:** ao abrir a loja de um NPC ou a Entrega Especializada da Grand Company, aparece uma janela com os itens marcados; você confirma e ele vende um a um.
- **Excluir lixo** e **Extrair matéria:** botões na barra inferior, sempre com lista para confirmar. Itens de gearset ou com matéria encaixada nunca são descartados.
- Filtro **Exibir**: extraíveis, prontos (100%) ou marcados.
- Todo o processo usa as janelas do próprio jogo, um item por vez, e pode ser parado. Automatizar ações pode ser contra os Termos de Serviço; use por sua conta e risco.

- Opção **Ocultar gearset do Armoury Chest** (Configurações): esconde as peças de gearset e mostra quantas são e quantos espaços estão realmente livres.
