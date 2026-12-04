
import sys

from fastapi.testclient import TestClient

import main

cliente = TestClient(main.app)
SIN_VENTAS = '2000-01-01'
SIN_VENTAS_2 = '2000-01-02'
BLACK_FRIDAY = '2026-11-27'


def esperar(condicion, descripcion):
    if not condicion:
        raise AssertionError(descripcion)
    print(f'  OK  {descripcion}')


def prueba_fecha_sin_ventas():
    print('\nFecha sin ventas (2000-01-01)')

    r = cliente.get('/resumen', params={'fecha': SIN_VENTAS})
    esperar(r.status_code == 200, '/resumen responde 200, no un error')
    esperar(r.json() == {'registros': 0, 'unidades': 0, 'ingresos': 0,
                         'margen_bruto': 0, 'moneda': 'USD'},
            '/resumen devuelve conteos y totales en cero')

    r = cliente.get('/productos/top', params={'fecha': SIN_VENTAS})
    esperar(r.status_code == 200 and r.json() == [],
            '/productos/top devuelve [] sin coincidencias')

    r = cliente.get('/comparar', params={'fecha_a': SIN_VENTAS,
                                         'fecha_b': SIN_VENTAS_2})
    cuerpo = r.json()
    esperar(r.status_code == 200, '/comparar con dos fechas vacias responde 200')
    for clave in ('ingresos', 'margen_bruto'):
        bloque = cuerpo[clave]
        esperar(bloque['a'] == 0 and bloque['b'] == 0
                and bloque['diferencia'] == 0,
                f'{clave}: totales y diferencia en cero')
        esperar(bloque['variacion_pct'] is None,
                f'{clave}: variacion_pct es null (no hay division entre cero)')

    r = cliente.get('/comparar', params={'fecha_a': SIN_VENTAS,
                                         'fecha_b': BLACK_FRIDAY})
    ingresos = r.json()['ingresos']
    esperar(ingresos['a'] == 0 and ingresos['diferencia'] == 1500
            and ingresos['variacion_pct'] is None,
            'valor inicial cero: diferencia 1500 y variacion null')

    r = cliente.get('/alertas', params={'fecha': SIN_VENTAS,
                                        'margen_minimo': 100})
    esperar(r.status_code == 200 and r.json() == [],
            '/alertas devuelve [] sin ventas')


def prueba_parametros_invalidos():
    print('\nParametros invalidos (error controlado 422)')
    casos = [
        ('/ventas', {'limite': 0}, 'limite=0'),
        ('/ventas', {'fecha': 'incorrecta'}, 'fecha=incorrecta'),
        ('/productos/top', {'limite': 11}, 'productos/top limite=11'),
        ('/comparar', {'fecha_a': '2026-11-26'}, 'comparar sin fecha_b'),
        ('/alertas', {'fecha': BLACK_FRIDAY}, 'alertas sin margen_minimo'),
        ('/alertas', {'margen_minimo': 101}, 'alertas margen_minimo=101'),
        ('/alertas', {'margen_minimo': -1}, 'alertas margen_minimo=-1'),
    ]
    for ruta, parametros, nombre in casos:
        r = cliente.get(ruta, params=parametros)
        esperar(r.status_code == 422, f'{nombre} -> HTTP 422')

    r = cliente.get('/ventas', params={'categoria': ' '})
    esperar(r.status_code == 422 and 'vacio' in r.json()['detail'],
            'filtro con solo espacios -> 422 con mensaje propio')


def prueba_consistencia():
    print('\nConsistencia entre rutas (Black Friday)')
    resumen = cliente.get('/resumen', params={'fecha': BLACK_FRIDAY}).json()
    top = cliente.get('/productos/top',
                      params={'fecha': BLACK_FRIDAY, 'limite': 10}).json()
    esperar(abs(sum(p['ingresos'] for p in top) - resumen['ingresos']) < 0.005,
            'los ingresos del ranking suman lo mismo que /resumen')
    esperar(len({p['producto'] for p in top}) == len(top),
            'el ranking no repite productos')

    alertas = cliente.get('/alertas', params={'fecha': BLACK_FRIDAY,
                                              'margen_minimo': 10}).json()
    esperar(len(alertas) == 2 and all(a['producto'] == 'Monitor' for a in alertas),
            'umbral 10: dos registros de Monitor')


if __name__ == '__main__':
    try:
        prueba_fecha_sin_ventas()
        prueba_parametros_invalidos()
        prueba_consistencia()
    except AssertionError as error:
        print(f'\nFALLO: {error}')
        sys.exit(1)
    print('\nCorrecto')
