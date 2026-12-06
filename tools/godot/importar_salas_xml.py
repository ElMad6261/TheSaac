"""Convierte el XML de salas de The Binding of Isaac (formato de Basement Renovator) a un JSON compacto
que lee el juego (scripts/rooms/RoomCatalog.cs).

Uso: python tools/godot/importar_salas_xml.py data/rooms/xml/contenido_de_isaac.xml data/rooms/salas_sotano.json

Solo se toman las salas normales de 1 × 1 (type=1, shape=1, 13 × 7 casillas): son las que caben en una
celda del mapa. De cada casilla solo se guardan las entidades que el proyecto puede representar con lo que
ya tiene (o con lo que se agregó para esto: llaves, cofres y vacíos). Enemigos y demás se descartan.

Códigos del JSON (una letra por entidad):
  R roca            1000 roca, 1001 roca con bomba
  V vasija          1002 roca alternativa, 1300 TNT, 1490-1501 cacas (obstáculos que se rompen)
  P púas            1930, 1931
  F fuego           1400, 1410 (fogatas: antorcha de pie)
  H vacío (pozo)    3000 pozo, 1900 bloque de metal (indestructible: aquí es un vacío)
  K llave           5.30
  B bomba           5.40
  C cofre           5.50
  L cofre con llave 5.60
  ? recogible al azar 5.0 (llave o bomba, al azar con la semilla)
  M moneda          5.20 (no hay monedas: se vuelve llave con baja probabilidad)

Formato de salida: {"salas": [{"v": variante, "d": dificultad, "w": peso, "p": "NSEO",
                                "e": [[x, y, "R"], [x, y, [["K", 1.0], ["B", 1.0]]], ...]}]}
Una casilla con varias entidades se guarda como lista de [código, peso]: el juego elige una con la semilla.
"""
import json
import sys
import xml.etree.ElementTree as ET


def codigo(tipo, variante):
    if tipo in (1000, 1001):
        return 'R'
    if tipo in (1002, 1300) or 1490 <= tipo <= 1501:
        return 'V'
    if tipo in (1930, 1931):
        return 'P'
    if tipo in (1400, 1410):
        return 'F'
    if tipo in (3000, 1900):
        return 'H'
    if tipo == 5:
        return {30: 'K', 40: 'B', 50: 'C', 60: 'L', 0: '?', 20: 'M'}.get(variante)
    return None


PUERTAS = {(6, -1): 'N', (6, 7): 'S', (13, 3): 'E', (-1, 3): 'O'}


def main(entrada, salida):
    salas = []
    for sala in ET.parse(entrada).getroot().iter('room'):
        if sala.get('type') != '1' or sala.get('shape') != '1':
            continue
        puertas = ''.join(sorted(
            (PUERTAS[(int(p.get('x')), int(p.get('y')))] for p in sala.iter('door')
             if p.get('exists') == 'True' and (int(p.get('x')), int(p.get('y'))) in PUERTAS),
            key='NSEO'.index))
        entidades = []
        for spawn in sala.iter('spawn'):
            x, y = int(spawn.get('x')), int(spawn.get('y'))
            if not (0 <= x < 13 and 0 <= y < 7):
                continue
            opciones = []
            for e in spawn.iter('entity'):
                c = codigo(int(e.get('type')), int(e.get('variant')))
                if c:
                    opciones.append([c, round(float(e.get('weight', '1')), 3)])
            if not opciones:
                continue
            if len(opciones) == 1:
                entidades.append([x, y, opciones[0][0]])
            else:
                entidades.append([x, y, opciones])
        salas.append({
            'v': int(sala.get('variant')),
            'd': int(sala.get('difficulty', '1')),
            'w': round(float(sala.get('weight', '1')), 3),
            'p': puertas,
            'e': entidades,
        })
    with open(salida, 'w', encoding='utf-8') as f:
        json.dump({'salas': salas}, f, ensure_ascii=False, separators=(',', ':'))
    print(f'{len(salas)} salas -> {salida}')


if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2])
