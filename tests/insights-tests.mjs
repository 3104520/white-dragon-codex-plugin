// Run with Node 24. All archive records, prompts' responses and model labels below are synthetic.
import assert from 'node:assert/strict'
import {spawnSync} from 'node:child_process'
import {DatabaseSync} from 'node:sqlite'
import {join,resolve} from 'node:path'
import {mkdtempSync,rmSync,mkdirSync,readFileSync} from 'node:fs'
import {createHash} from 'node:crypto'

const base=process.argv[2]?resolve(process.argv[2]):resolve(import.meta.dirname,'../marketplace/plugins/white-dragon/insights')
const profile=mkdtempSync(join(import.meta.dirname,'insights-test-'))
function run(mode,input){
  const {status,stdout,stderr}=spawnSync(process.execPath,
    ['--no-addons','--no-warnings',join(base,'insights.mjs'),mode],{
      encoding:'utf8',input:JSON.stringify(input),timeout:12000,
      env:{APPDATA:profile,SystemRoot:process.env.SystemRoot,TEMP:profile,TMP:profile}
    })
  assert.equal(status,0,stderr)
  return JSON.parse(stdout)
}
function dateKey(offset) {
  const d=new Date()
  d.setDate(d.getDate()+offset)
  return [d.getFullYear(),String(d.getMonth()+1).padStart(2,'0'),String(d.getDate()).padStart(2,'0')].join('-')
}
function session(n) {
  return {title:'private-title',projectId:'private-project',totalTokens:n,inputTokens:8,
    cacheReadTokens:n-10,outputTokens:2,reasoningTokens:1,messageCount:1,
    costUsd:0.01,models:{demo:n},timedOutputTokens:2,timedDurationMs:1000}
}
try {
  assert.equal(run('archive').error,'missing')
  const path=join(profile,'Token Monitor')
  mkdirSync(path)
  const file=join(path,'session-usage-archive.sqlite')
  const db=new DatabaseSync(file)
  db.exec('CREATE TABLE sessions(session_key TEXT PRIMARY KEY,entry_json TEXT)')
  const insert=db.prepare('INSERT INTO sessions VALUES(?,?)')
  const day=dateKey(0), early=day+'T01:00:00.000Z', late=day+'T01:01:00.000Z'
  insert.run('private-id',JSON.stringify({client:'codex',days:{
    [day]:{capturedAt:early,session:session(15)},
    [dateKey(-6)]:{capturedAt:early,session:session(40)},
    [dateKey(-7)]:{capturedAt:early,session:session(80)},
    [dateKey(-30)]:{capturedAt:early,session:session(5000)}},
    periodWindows:{today:{day,capturedAt:late}},periods:{today:session(20),month:session(30000)}}))
  insert.run('private-2',JSON.stringify({client:'dsh',days:{[day]:{capturedAt:late,session:session(25)}},
    periodWindows:{today:{day,capturedAt:early}},periods:{today:session(10)}}))
  insert.run('private-3',JSON.stringify({client:'codex',day,periods:{today:session(50)}}))
  insert.run('private-4',JSON.stringify({client:'dsh',periods:{allTime:session(99999)}}))
  db.close()
  const hash=()=>createHash('sha256').update(readFileSync(file)).digest('hex')
  const before=hash()
  const a=run('archive')
  assert.equal(hash(),before)
  assert(!JSON.stringify(a).includes('private-'))
  assert.deepEqual(a.periods.map(p=>p.total),[70,95,110,135,190,215])
  for(const p of a.periods){
    assert.equal(p.models[0].tokens,p.total)
    assert.equal(p.trend.reduce((s,r)=>s+r.total,0),p.total)
    assert.equal(p.input+p.cached+p.output,p.total)
    assert.equal(p.duration,p.entries*1000)
  }
  console.log('Archive OK: six periods, overlap, midnight, date boundaries, missing DB, read-only and data minimization.')
  const qs=run('questions').questions
  assert.equal(new Set(qs.map(q=>q.expected_count)).size,3)
  assert(qs.every(q=>q.expected_count>=292 && q.expected_count<=332 && q.prompt.length>40))
  let seed=3124
  const random=()=> (seed=seed*16807%2147483647)/2147483647
  const samples=Array.from({length:3},()=>({expected_count:300,
    text:Array.from({length:300},(_,i)=>(i%2===0?1:180)+Math.floor(random()*170)).join(' ')}))
  assert.equal(run('score',[]).error,'input')
  assert.equal(run('score',[{expected_count:300,text:'1 2 3'}]).error,'short')
  assert.equal(run('score',[samples[0],samples[0]]).error,'duplicate')
  assert.equal(run('score',[{expected_count:300,text:Array.from({length:300},(_,i)=>i+1).join(' ')}]).error,'not_model')
  for(const n of [1,2,3]){
    const r=run('score',samples.slice(0,n))
    assert.equal(r.decision,n===3?'scored':'partial')
    assert.equal(r.size,84)
    assert.equal(r.rows.length,5)
    assert(r.rows.every(m=>m.name && (n===3 ? Number.isFinite(m.p) && m.p>=0 && m.p<=1 : m.p===null)))
    assert(!JSON.stringify(r).includes(samples[0].text))
  }
  console.log('Offline synthetic scoring OK: local challenges, short, duplicate, non-model, ranks and probabilities.')
} finally {
  rmSync(profile,{force:true,recursive:true})
}
