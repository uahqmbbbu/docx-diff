import {readFileSync,writeFileSync} from 'node:fs';
import {strict as assert} from 'node:assert';
const dir=process.argv[2]||'report/history';
const rows=readFileSync('testdata/paper-history/versions.tsv','utf8').trimEnd().split('\n').slice(1).map(line=>line.split('\t'));
const esc=s=>s.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
let count=0, wording=0, media=0, zero=0;
const issues=[];
function review(pair,part,r,adjacent){
  const key=pair+'-'+part;
  const {changes,summary:s}=JSON.parse(readFileSync(dir+'/'+key+'/diff.json'));
  const html=readFileSync(dir+'/'+key+'/index.html','utf8');
  const groups=(html.match(/<article id="/g)||[]).length;
  assert.equal(changes.length,s.total,key);
  assert.equal(s.total===0,groups===0,key);
  count++;
  if(!s.total) zero++;
  if(adjacent){
    const expected=r[part==='main'?3:4]!=='+0/-0';
    const text=changes.some(c=>!!(c.beforeText||c.afterText) && c.beforeText!==c.afterText &&
        ['content','structure'].includes(c.category));
    if(expected) wording++;
    if(expected!==text) issues.push(key+' text');
    if(part==='main'){
      if(r[5]==='是') media++;
      if((r[5]==='是')!==(s.media>0)) issues.push(key+' image');
    }
  }
  if(['32-33','33-35','62-63'].includes(pair)) assert.equal(s.total,0,key);
  assert.ok(changes.every(c=>html.includes('"'+c.id+'"')||html.includes(c.id+'</small>')),key+' id');
  // A wording edit shifts run lengths. Alone it must not add a format record.
  const shape=x=>[...new Set((x||'').split(/(?:\|runs=|,)(?:\d+|\*):(?=style=)/))].join();
  const pieces=x=>(x?.formatting||[]).map(f=>f.text+'|'+f.style).sort().join();
  assert.ok(!changes.some(c=>c.category==="format"&&c.beforeText!==c.afterText&&
    shape(c.beforeStyle)===shape(c.afterStyle)&&pieces(c.beforeInfo)===pieces(c.afterInfo)),key+" wording");
  if(key==="38-39-main") assert.ok(html.includes("与下段同页 否")&&html.includes("段中不分页 否"),key);
  assert.ok(html.includes("原稿 · ")&&html.includes("改稿 · "),key+" labels");
  assert.ok(!changes.some(c=>c.category==='format'&&c.beforeText===c.afterText&&
    shape(c.beforeStyle)===shape(c.afterStyle)&&JSON.stringify(c.beforeInfo?.formatting??[])===JSON.stringify(c.afterInfo?.formatting??[])),key+' format');
  if(pair==='49-50'){
    // Only the base style changed. Styles that inherit from it must show the change too.
    assert.ok(changes.filter(c=>c.category==='format').every(c=>c.beforeInfo.styleDescription!==c.afterInfo.styleDescription),key);
    assert.ok(groups<10,key);
  }
  if(pair==='61-62'){
    assert.equal(s.content,0);
    assert.ok(html.includes('上边框') && html.includes('首行下边框') && groups<s.total,key);
  }
  if(pair==='63-64' && part==='main'){
    assert.equal(s.media,1);
    assert.equal(changes.filter(c=>c.operation==='move' && c.beforeMediaHash && c.beforeMediaHash===c.afterMediaHash).length,2);
  }
  if(!s.total) return '<td class="none"><a href="'+key+'/index.html">无差异</a></td>';
  const detail=[['文字',s.content],['格式',s.format],['布局',s.layout],['图',s.media],['结构',s.structure]].filter(t=>t[1]).map(t=>'<span>'+t[0]+' <b>'+t[1]+'</b></span>').join('');
  return '<td><a href="'+key+'/index.html">'+groups+' 处改动</a><small>'+s.total+' 条记录</small><div>'+detail+'</div></td>';
}
function line(pair,note,row,adjacent=true){
  return '<tr><th>'+pair.replace('-',' → ')+'</th><td>'+esc(note)+'</td>'+review(pair,'main',row,adjacent)+review(pair,'si',row,adjacent)+'</tr>';
}
const table=rows.slice(1).map((r,i)=>line(rows[i][0].slice(0,2)+'-'+r[0].slice(0,2),r.slice(7).join(' '),r)).reverse();
const cross=[line('33-35','还原对照',null,false),line('02-78','初稿至最新版',null,false)];
const stats={versions:rows.length,count,wording,media,zero,issues};
console.log(stats);
writeFileSync(dir+'/summary.json',JSON.stringify(stats,null,2));
writeFileSync(dir+'/index.html',`<!doctype html><html lang="zh-CN"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="color-scheme" content="light dark">
<title>论文历史对照</title><style>
:root{--bg:#faf9f5;--tint:#f0eee6;--text:#141413;--muted:#696761;--clay:#d97757}
@media(prefers-color-scheme:dark){:root{--bg:#262624;--tint:#30302e;--text:#f5f4ee;--muted:#aeaba2}}
*{box-sizing:border-box}[hidden]{display:none!important}
body{margin:0 auto;padding:64px 48px 96px;max-width:1280px;background:var(--bg);color:var(--text);font:15px/1.6 "Segoe UI",system-ui,"PingFang SC","Microsoft YaHei UI","Microsoft YaHei","Noto Sans CJK SC",sans-serif;-webkit-font-smoothing:antialiased}
h1{font:500 clamp(36px,5vw,58px)/1.15 "Source Serif 4","Source Serif Pro",Charter,Cambria,Georgia,"Noto Serif","Liberation Serif","Noto Serif SC","Noto Serif CJK SC","Source Han Serif SC","Songti SC","Microsoft YaHei",serif;letter-spacing:-.02em;margin:0 0 18px}
p{margin:0;color:var(--muted);font-size:16px}
input{font:inherit;height:40px;width:300px;max-width:100%;padding:0 14px;margin:32px 0 20px;border:0;border-radius:9px;background:var(--tint);color:inherit}
input::placeholder{color:var(--muted);opacity:1}
:focus-visible{outline:2px solid var(--clay);outline-offset:2px;border-radius:9px}
table{border-collapse:separate;border-spacing:0;width:calc(100% + 32px);margin:0 -16px}
td,th{padding:14px 16px;text-align:left;vertical-align:top}
tbody tr:hover>*{background:var(--tint)}tr>:first-child{border-radius:12px 0 0 12px}tr>:last-child{border-radius:0 12px 12px 0}
thead th{position:sticky;top:0;background:var(--bg);font-weight:400;color:var(--muted)}
th{white-space:nowrap;font-weight:600;font-variant-numeric:tabular-nums}td:nth-child(2){width:38%}
a{color:inherit;font-weight:600;text-decoration:underline;text-decoration-color:var(--clay);text-decoration-thickness:1.5px;text-underline-offset:4px}
a:hover{text-decoration-thickness:2.5px}.none a{color:var(--muted);font-weight:400;text-decoration:none}.none a:hover{text-decoration:underline}
small{color:var(--muted);margin-left:12px;font-size:13.5px}td div{display:flex;flex-wrap:wrap;gap:0 14px;margin-top:2px;color:var(--muted);font-size:13.5px}td b{font-weight:400;color:var(--text)}
@media(max-width:680px){body{padding:36px 20px 60px}table{margin:0;width:100%}thead{display:none}tr{display:block;padding:14px 0}td,th{display:block;width:auto!important;padding:2px 0}tbody tr:hover>*{background:none}td:nth-child(3):before{content:"正文　"}td:nth-child(4):before{content:"补充材料　"}}
</style>
<h1>论文历史对照</h1><p>${rows.length} 版，${count} 组比较，${zero} 组无差异，仅限本地审阅。</p>
<p>处数为合并同类后的数量，记录数对应 diff.json。跨版本对照列在最前。</p>
<input type="search" placeholder="按版本、提交说明筛选" aria-label="按版本、提交说明筛选">
<table><thead><tr><th>版本</th><th>提交说明</th><th>正文</th><th>补充材料</th></tr></thead><tbody>${[...cross,...table].join('\n')}</tbody></table>
<script>document.querySelector('input').oninput=e=>{for(const r of document.querySelectorAll('tbody tr'))r.hidden=!r.textContent.toLowerCase().includes(e.target.value.toLowerCase())}</script></html>`);
assert.deepEqual(issues,[]);
