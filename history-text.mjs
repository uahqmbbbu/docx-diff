// Pandoc history fixtures only. Compare paragraph multisets without whitespace or order.
const output=process.argv[2]||"report/history";
import {readFileSync,readdirSync} from 'node:fs';
import {execFileSync} from 'node:child_process';
const root='testdata/paper-history/';
const versions=readdirSync(root).filter(x=>/^\d\d-/.test(x)).sort();
const cache=new Map();
function paras(n,k){
 const id=n+k;
 if(cache.has(id))return cache.get(id);
 const xml=execFileSync('unzip',['-p',root+versions[n-1]+'/paper-'+(k==='si'?'si-':'')+'draft.docx','word/document.xml'],{maxBuffer:8e6,encoding:'utf8'});
 const ps=Array.from(xml.matchAll(/<w:p(?: [^>]*)?>([\s\S]*?)<\/w:p>/g),m=>Array.from(m[1].matchAll(/<(?:w|m):t(?: [^>]*)?>([^<]*)<\/(?:w|m):t>/g),x=>x[1]).join('').replaceAll('&lt;','<').replaceAll('&gt;','>').replaceAll('&quot;','"').replaceAll('&apos;',"'").replaceAll('&amp;','&'));
 cache.set(id,ps);return ps;
}
let issues=0,total=0;
for(const dir of readdirSync(output).filter(x=>/^\d\d-/.test(x))){
 const [i,j,k]=dir.split('-'), counts=new Map();
 function add(text,n){let s=text?.normalize().replace(/\s/g,'');if(!s)return;counts.set(s,(counts.get(s)||0)+n)}
 for(let p of paras(i,k))add(p,-1);
 for(let p of paras(j,k))add(p,1);
 const apply=c=>{
 if(c.cellChanges){c.cellChanges.forEach(apply);return}
 if(!['content','structure'].includes(c.category))return;
 for(const p of c.beforeParts??[{text:c.beforeText}])add(p.text,1);
 for(const p of c.afterParts??[{text:c.afterText}])add(p.text,-1);
 };
 JSON.parse(readFileSync(output+'/'+dir+'/diff.json')).changes.forEach(apply);
 const err=[...counts].filter(([s,v])=>v);
 if(err.length){if(issues<10)console.log(dir,err.length,err.slice(0,3).map(([s,v])=>[s.length,v]));issues++}
 total++;
}
console.log({issues,total})
if(issues || total!==158) process.exitCode=1;
