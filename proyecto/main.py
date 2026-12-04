from pathlib import Path
from datetime import date
from decimal import Decimal, InvalidOperation, ROUND_HALF_UP
import pandas as pd
from fastapi import FastAPI, Depends, HTTPException, Query

BASE = Path(__file__).resolve().parent
app = FastAPI(title='Black Friday de Comercial El Torogoz')


def centavos(texto):
    try:
        valor = Decimal(texto)
        if not valor.is_finite() or not 0 <= valor <= 1_000_000:
            return None
        return int((valor * 100).quantize(
            Decimal('1'), rounding=ROUND_HALF_UP))
    except (InvalidOperation, ValueError):
        return None

def cargar_datos():
    df = pd.read_csv(BASE / 'datos.csv', dtype=str,
                     keep_default_na=False)
    originales = len(df)
    for columna in df.columns:
        df[columna] = df[columna].str.strip()
    df = df.drop_duplicates().copy()
    duplicados = originales - len(df)
    df['fecha'] = pd.to_datetime(
        df['fecha'], format='%Y-%m-%d', errors='coerce')
    df['cantidad'] = pd.to_numeric(df['cantidad'], errors='coerce')
    precios = ['precio_normal', 'precio_venta', 'costo_unitario']
    for columna in precios:
        df[columna] = df[columna].map(centavos)
    validas = (
        df['fecha'].notna()
        & df['id'].ne('') & ~df['id'].duplicated(keep=False)
        & df['producto'].ne('') & df['categoria'].ne('')
        & df['sucursal'].ne('')
        & df['cantidad'].between(1, 1_000_000)
        & df['cantidad'].mod(1).eq(0)
        & df[precios].notna().all(axis=1)
        & df['precio_normal'].gt(0) & df['precio_venta'].gt(0)
        & df['precio_venta'].le(df['precio_normal'])
    )
    descartadas = int((~validas).sum())
    df = df.loc[validas].copy()
    for columna in ['cantidad', *precios]:
        df[columna] = df[columna].astype('int64')
    df['ingreso'] = df['cantidad'] * df['precio_venta']
    df['margen_bruto'] = df['cantidad'] * (
        df['precio_venta'] - df['costo_unitario'])
    df['fecha'] = df['fecha'].dt.strftime('%Y-%m-%d')
    informe = dict(originales=originales, duplicados=duplicados,
                   descartadas=descartadas, validas=len(df))
    return df, informe

def seleccionar(fecha: date | None = None,
                categoria: str | None = None,
                sucursal: str | None = None):
    df, _ = cargar_datos()
    if fecha is not None:
        df = df[df['fecha'] == fecha.isoformat()]
    for campo, valor in [('categoria', categoria),
                          ('sucursal', sucursal)]:
        if valor is not None:
            if not valor.strip():
                raise HTTPException(422, 'El filtro no puede estar vacio')
            df = df[df[campo].str.casefold() == valor.strip().casefold()]
    return df.copy()


@app.get('/')
def inicio():
    return {'mensaje': 'API de Black Friday activa',
            'negocio': 'Comercial El Torogoz', 'documentacion': '/docs'}


@app.get('/calidad')
def calidad():
    return cargar_datos()[1]


@app.get('/ventas')
def ventas(limite: int = Query(10, ge=1, le=100),
           df=Depends(seleccionar)):
    pagina = df.head(limite).copy()
    for col in ['precio_normal', 'precio_venta', 'costo_unitario',
                'ingreso', 'margen_bruto']:
        pagina[col] = pagina[col] / 100
    return {'total': len(df), 'mostrando': len(pagina),
            'registros': pagina.to_dict(orient='records')}


@app.get('/resumen')
def resumen(df=Depends(seleccionar)):
    return {'registros': len(df),
            'unidades': int(df['cantidad'].sum()),
            'ingresos': int(df['ingreso'].sum()) / 100,
            'margen_bruto': int(df['margen_bruto'].sum()) / 100,
            'moneda': 'USD'}

#r1

@app.get('/productos/top')
def productos_top(limite: int = Query(10, ge=1, le=10),
                  df=Depends(seleccionar)):
    if df.empty:
        return []

    top = (
        df.groupby('producto', as_index=False)
          .agg(unidades=('cantidad', 'sum'),
               ingresos=('ingreso', 'sum'),
               margen_bruto=('margen_bruto', 'sum'))
          .sort_values(['ingresos', 'producto'],
                       ascending=[False, True])
          .head(limite)
    )

    return [
        {'producto': str(fila.producto),
         'unidades': int(fila.unidades),
         'ingresos': int(fila.ingresos) / 100,
         'margen_bruto': int(fila.margen_bruto) / 100}
        for fila in top.itertuples(index=False)
    ]

#r2

@app.get('/comparar')
def comparar(fecha_a: date = Query(...),
             fecha_b: date = Query(...),
             categoria: str | None = None,
             sucursal: str | None = None):
    datos_a = seleccionar(fecha_a, categoria, sucursal)
    datos_b = seleccionar(fecha_b, categoria, sucursal)

    ingresos_a = int(datos_a['ingreso'].sum())
    ingresos_b = int(datos_b['ingreso'].sum())
    margen_a = int(datos_a['margen_bruto'].sum())
    margen_b = int(datos_b['margen_bruto'].sum())

    def resultado(a, b):
        return {
            'a': a / 100,
            'b': b / 100,
            'diferencia': (b - a) / 100,
            'variacion_pct': None if a == 0 else 100 * (b - a) / a,
        }

    return {
        'fecha_a': fecha_a.isoformat(),
        'fecha_b': fecha_b.isoformat(),
        'ingresos': resultado(ingresos_a, ingresos_b),
        'margen_bruto': resultado(margen_a, margen_b),
    }


#r3

@app.get('/alertas')
def alertas(margen_minimo: float = Query(..., ge=0, le=100),
            df=Depends(seleccionar)):
    if df.empty:
        return []

    margen = 100 * (
        df['precio_venta'] - df['costo_unitario']
    ) / df['precio_venta']

    alertas_df = df.assign(margen_pct=margen)
    alertas_df = alertas_df[alertas_df['margen_pct'] < margen_minimo]

    return alertas_df[['producto', 'sucursal', 'margen_pct']].to_dict(
        orient='records')
