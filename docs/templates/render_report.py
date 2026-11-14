#!/usr/bin/env python3
"""Render a fixed-layout HTML Code Review report from JSON. Python standard library only."""
import argparse
import html
import json
from datetime import datetime
from pathlib import Path

E = lambda x: html.escape(str(x), quote=True)

def lines(value):
    if isinstance(value, list):
        return ''.join(f'<p>{E(x)}</p>' for x in value)
    return E(value or '')

def path_cell(items):
    if isinstance(items, str): items = [items]
    return ''.join(f'<span class="path">{E(item)}</span>' for item in (items or []))

def rows_findings(items):
    result=[]
    for i,item in enumerate(items,1):
        priority=str(item.get('priority','Low')).title()
        if priority not in ('High','Medium','Low'): priority='Low'
        result.append('<tr data-priority="'+E(priority)+'">'
                      f'<td><span class="tag {priority.lower()}">{E(priority)}</span><span class="id">{E(item.get("id",f"DD-{i:02d}"))}</span></td>'
                      f'<td>{"<br>".join(E(s) for s in item.get("category",[]))}</td>'
                      f'<td>{path_cell(item.get("locations",[]))}</td>'
                      f'<td>{lines(item.get("evidence", ""))}</td>'
                      f'<td>{lines(item.get("fix", ""))}</td></tr>')
    return '\n'.join(result) if result else '<tr><td colspan="5">Подтверждённых замечаний нет.</td></tr>'

def rows_risks(items):
    return '\n'.join(f'<tr><td><strong>{E(x.get("id",""))} · {E(x.get("title",""))}</strong>{path_cell(x.get("locations",[]))}</td><td>{lines(x.get("basis",""))}</td></tr>' for x in items) or '<tr><td colspan="2">Потенциальных рисков не указано.</td></tr>'

def rows_checks(items):
    return '\n'.join(f'<tr><td>{E(x.get("name",""))}</td><td>{lines(x.get("result",""))}</td></tr>' for x in items) or '<tr><td colspan="2">Проверки не выполнялись.</td></tr>'

def rows_diag(items):
    return '\n'.join(f'<tr><td><code>{E(x.get("code",""))}</code></td><td>{path_cell(x.get("file",""))}</td><td>{E(x.get("position",""))}</td><td>{E(x.get("description",""))}</td></tr>' for x in items) or '<tr><td colspan="4">Записей диагностики нет.</td></tr>'

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument('data',type=Path)
    ap.add_argument('--template',type=Path,default=Path(__file__).with_name('code-review-template.html'))
    ap.add_argument('--output-dir',type=Path,default=Path('artifacts/code-review'))
    args=ap.parse_args()
    data=json.loads(args.data.read_text(encoding='utf-8'))
    text=args.template.read_text(encoding='utf-8')
    findings=data.get('findings',[])
    priorities={p:sum(1 for item in findings if str(item.get('priority','')).lower()==p.lower()) for p in ('High','Medium','Low')}
    statistics=data.get('diagnostic_counts',{})
    numbers=[(priorities['High'],'High'),(priorities['Medium'],'Medium'),(priorities['Low'],'Low'),(statistics.get('warnings','—'),'предупреждений сборки'),(statistics.get('whitespace','—'),'WHITESPACE')]
    stats=''.join(f'<div class="stat"><b>{E(v)}</b><span>{E(label)}</span></div>' for v,label in numbers)
    diag=data.get('diagnostics',[])
    replacements={
        'EYEBROW': E('code_reviewer · '+data.get('scope','аудит')+' · '+data.get('date',datetime.now().strftime('%d.%m.%Y'))),
        'TITLE':E(data.get('title','DiabetesDiary: результаты аудита')),
        'SUMMARY':E(data.get('summary','')),
        'STATS':stats,
        'NOTE':E(data.get('note','')),
        'COUNT':E(f'Показано {len(findings)} из {len(findings)}'),
        'FINDINGS':rows_findings(findings),
        'RISKS':rows_risks(data.get('risks',[])),
        'TEST_GAPS':''.join(f'<li>{E(x)}</li>' for x in data.get('test_gaps',[])) or '<li>Критичных пробелов тестов не выявлено.</li>',
        'CHECKS':rows_checks(data.get('checks',[])),
        'UNCHECKED':E(data.get('unchecked','Не указано.')),
        'DETAILS_TITLE':E(f'Полная диагностика форматтера: {len(diag)} записей'),
        'DETAILS_NOTE':E(data.get('diagnostics_note','Диагностические записи не обязательно являются независимыми ошибками.')),
        'DETAILS_LINK': '',
        'DIAGNOSTICS':rows_diag(diag),
        'FOOTER':E(data.get('footer','Отчёт code_reviewer. Источники и проверки указаны выше.'))
    }
    for k,v in replacements.items():
        tag='{{'+k+'}}'
        if tag not in text:raise ValueError('Missing template placeholder: '+tag)
        text=text.replace(tag,v)
    outdir=args.output_dir;outdir.mkdir(parents=True,exist_ok=True)
    # Never overwrite a previous report.
    stem='code-review-'+datetime.now().strftime('%Y%m%d-%H%M%S')
    dest=outdir/(stem+'.html')
    counter=2
    while dest.exists():
        dest=outdir/(stem+'-'+str(counter)+'.html');counter+=1
    dest.write_text(text,encoding='utf-8')
    print(dest.resolve())

if __name__=='__main__': main()
