"""Testes do que o servidor decide sem o Hyprland: python3 -m unittest test_servidor"""
import unittest
from servidor import janela_principal

ES = {'class': 'es-de', 'fullscreen': 0}


class JanelaPrincipal(unittest.TestCase):
    def test_escolhe_a_que_nao_foi_para_o_celular(self):
        info = {'0xa': ES, '0xb': {'class': 'azahar', 'fullscreen': 0}, '0xc': {'class': 'azahar', 'fullscreen': 0}}
        self.assertEqual(janela_principal(info, {'0xa'}, '0xc', '0xa'), ('0xb', True))

    def test_ja_em_tela_cheia_nao_alterna(self):
        info = {'0xa': ES, '0xb': {'class': 'eden-cli', 'fullscreen': 2}, '0xc': {'class': 'eden-cli', 'fullscreen': 0}}
        self.assertEqual(janela_principal(info, {'0xa'}, '0xc', '0xa'), ('0xb', False))

    def test_fora_do_es_de_so_da_o_foco(self):
        info = {'0xz': {'class': 'kitty', 'fullscreen': 0}, '0xb': {'class': 'melonDS', 'fullscreen': 0}, '0xc': {'class': 'melonDS', 'fullscreen': 0}}
        self.assertEqual(janela_principal(info, {'0xz'}, '0xc', '0xz'), ('0xb', False))

    def test_programa_de_uma_janela_so(self):
        info = {'0xa': ES, '0xc': {'class': 'python3', 'fullscreen': 0}}
        self.assertEqual(janela_principal(info, {'0xa'}, '0xc', '0xa'), (None, False))

    def test_sem_janela_anterior(self):
        info = {'0xb': {'class': 'azahar', 'fullscreen': 0}, '0xc': {'class': 'azahar', 'fullscreen': 0}}
        self.assertEqual(janela_principal(info, set(), '0xc', None), ('0xb', False))


if __name__ == '__main__':
    unittest.main()
