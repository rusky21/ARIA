import { useEffect, useRef, useState } from 'react';
import type { KeyboardEvent } from 'react';
import type { DesktopBridge } from './desktopBridge';
import type { DiscoveryReport, DiscoveryScope } from './discoveryContracts';
import type { MdnsReport, MdnsScope } from './mdnsContracts';
import { Icon } from './Icon';
import type { EquipmentPassport } from './equipmentPassportContracts';
import { EquipmentPassportView } from './EquipmentPassportView';
import type {EquipmentInspectionReport} from './equipmentInspectionContracts';

const labels = { 'service-detected':'Сервис отвечает', 'authentication-required':'Требуется авторизация', 'not-recognized':'Сервис не распознан',
  'response-rejected':'Ответ отклонён', unavailable:'Недоступен', 'timed-out':'Время ожидания истекло' };
const inspectionMessages = {completed:'Параметры прочитаны. Отсутствующие поля остались неизвестными.',declined:'Чтение не разрешено. Запрос не отправлялся.',cancelled:'Чтение отменено. Новые сведения не записаны.',
  'scope-changed':'Паспорт или сеть изменились. Повторите чтение.','authentication-required':'Нужна авторизация. Параметры не получены.','not-recognized':'Ожидаемые параметры Klipper не получены.',
  'response-rejected':'Ответ не прошёл проверку. Его параметры не использованы.',unavailable:'Сервис недоступен. Параметры не получены.','timed-out':'Время чтения истекло. Можно повторить.'};
export function EquipmentPanel({ native, onClose }: { native: DesktopBridge | null; onClose: () => void }) {
  const [scope,setScope] = useState<DiscoveryScope|null>(null), [report,setReport] = useState<DiscoveryReport|null>(null);
  const [pending,setPending] = useState<'loading'|'configure'|'scan'|'browse'|'mdns-configure'|'adopt'|'review'|'inspect'|null>(native ? 'loading' : null);
  const [mdnsScope,setMdnsScope]=useState<MdnsScope|null>(null),[mdnsReport,setMdnsReport]=useState<MdnsReport|null>(null);
  const [used,setUsed]=useState<Set<string>>(()=>new Set()),[now,setNow]=useState(Date.now);
  const [error,setError] = useState(''), [cancelling,setCancelling] = useState(false);
  const [passports,setPassports]=useState<EquipmentPassport[]>([]);
  const [reviewNotice,setReviewNotice]=useState('');
  const [inspectionReport,setInspectionReport]=useState<EquipmentInspectionReport|null>(null),inspection=useRef<string|null>(null);
  const controller = useRef<AbortController|null>(null), generation = useRef(0), busy = useRef(false), scan = useRef<string|null>(null);
  const panel = useRef<HTMLElement>(null);
  const scopeId = useRef<string|null>(null);
  const mdnsScopeId=useRef<string|null>(null),browse=useRef<string|null>(null);
  function acceptScope(value: DiscoveryScope|null) { if (scopeId.current !== (value?.scopeId??null)) {setReport(null);setPassports([]);setReviewNotice('');setInspectionReport(null);} scopeId.current=value?.scopeId??null; setScope(value); }
  function acceptMdnsScope(value:MdnsScope|null){if(mdnsScopeId.current!==(value?.scopeId??null)){setMdnsReport(null);setUsed(new Set());}mdnsScopeId.current=value?.scopeId??null;setMdnsScope(value);}
  async function fresh(token:AbortController,next:number){if(!native)return null;const [state,mdns]=await Promise.all([native.discoveryState(token.signal),native.mdnsState(token.signal)]);
    if(!token.signal.aborted&&next===generation.current){acceptScope(state.scope);acceptMdnsScope(mdns.scope);}
    let values:EquipmentPassport[]=[];
    try{values=state.scope?await Promise.all(state.scope.targets.map(t=>native.equipmentPassport(state.scope!,t.targetId,token.signal))):[];}
    catch(e){if(!token.signal.aborted&&next===generation.current)setPassports([]);throw e;}
    if(!token.signal.aborted&&next===generation.current){setPassports(values);setNow(Date.now());}return state;}
  async function refresh() {
    if (!native || busy.current) return;
    const next = ++generation.current, token = new AbortController(); controller.current?.abort(); controller.current = token;
    try { await fresh(token,next); }
    catch (e) { if (!token.signal.aborted && next===generation.current) setError(e instanceof Error ? e.message : 'Не удалось прочитать область.'); }
    finally { if (!token.signal.aborted && next===generation.current) setPending(null); }
  }
  useEffect(() => {
    const previous = document.activeElement as HTMLElement|null;
    panel.current?.querySelector<HTMLButtonElement>('[aria-label="Закрыть оборудование"]')?.focus();
    const backgrounds = Array.from(document.querySelectorAll<HTMLElement>('.rail,.workspace')).map(node=>({node,inert:node.hasAttribute('inert')}));
    backgrounds.forEach(({node})=>node.setAttribute('inert',''));
    void refresh(); window.addEventListener('focus',refresh); const stopWatching=native?.watchDiscovery(()=>void refresh());
    return () => { generation.current++; controller.current?.abort(); stopWatching?.(); backgrounds.forEach(({node,inert})=>{if(!inert)node.removeAttribute('inert');}); window.removeEventListener('focus',refresh); previous?.focus(); };
  },[]);
  useEffect(() => {
    if (!scope) return;
    const delay = Math.max(0,Math.min(300_000,Date.parse(scope.expiresAt)-Date.now()+30));
    const timer = setTimeout(()=>void refresh(),delay); return ()=>clearTimeout(timer);
  },[scope]);
  useEffect(()=>{if(!mdnsScope)return;const timer=setTimeout(()=>void refresh(),Math.max(0,Math.min(300_000,Date.parse(mdnsScope.expiresAt)-Date.now()+30)));return()=>clearTimeout(timer);},[mdnsScope]);
  useEffect(()=>{const expiry=mdnsReport?.candidates.map(c=>Date.parse(c.expiresAt)).filter(t=>t>now).sort((a,b)=>a-b)[0];if(!expiry)return;
    const timer=setTimeout(()=>setNow(Date.now()),Math.max(0,expiry-Date.now()+20));return()=>clearTimeout(timer);},[mdnsReport,now]);
  useEffect(()=>{const expiry=passports.flatMap(p=>p.facts.flatMap(f=>f.evidence.filter(e=>e.isCurrent).map(e=>Date.parse(e.expiresAt)))).filter(t=>t>now).sort((a,b)=>a-b)[0];
    if(!expiry)return;const timer=setTimeout(()=>{setNow(Date.now());void refresh();},Math.max(0,expiry-Date.now()+20));return()=>clearTimeout(timer);},[passports,now]);
  async function configure() {
    if (!native || busy.current) return; busy.current = true; const next = ++generation.current;
    controller.current?.abort(); const token = new AbortController(); controller.current=token; setPending('configure'); setError('');
    try {
      const selected = await native.configureDiscovery(token.signal);
      if (!token.signal.aborted && next===generation.current && selected) { setReport(null); acceptScope(selected); }
    } catch(e) { if (!token.signal.aborted) setError(e instanceof Error ? e.message : 'Не удалось выбрать область.'); }
    finally { if (next===generation.current) { busy.current=false; setPending(null); } }
  }
  async function startScan() {
    if (!native || !scope || busy.current) return;
    busy.current=true; const next=++generation.current, id=crypto.randomUUID(); scan.current=id;
    controller.current?.abort(); const token = new AbortController(); controller.current=token;
    setPending('scan'); setReport(null); setError(''); setCancelling(false);
    try {
      await http(scope,id,token,next);
    } catch(e) { if (!token.signal.aborted && next===generation.current) {
      setError(e instanceof Error ? e.message : 'Опрос не завершён.');
      try { await fresh(token,next); } catch { /* The visible error remains; no result is inferred. */ }
    } }
    finally { if (next===generation.current) { scan.current=null; busy.current=false; setPending(null); setCancelling(false); } }
  }
  async function http(input:DiscoveryScope,id:string,token:AbortController,next:number){
    if(!native)return;scan.current=id;setPending('scan');setReport(null);
    const value=await native.scanDiscovery(input,id,token.signal),state=await fresh(token,next);
    if(!token.signal.aborted&&next===generation.current){setReport(state?.scope?.scopeId===value.scopeId?value:null);
      if(value.status==='scope-changed')setError('Сеть или срок области изменились. Выберите адреса заново.');}
  }
  async function findNetwork(){
    if(!native||busy.current)return;busy.current=true;const next=++generation.current;controller.current?.abort();const token=new AbortController();controller.current=token;
    setPending('mdns-configure');setMdnsReport(null);setUsed(new Set());setError('');setCancelling(false);
    try{
      let selected=(await native.mdnsState(token.signal)).scope;
      if(!selected)selected=await native.configureMdns(token.signal);if(!selected)return;
      if(token.signal.aborted||next!==generation.current)return;acceptMdnsScope(selected);
      const id=crypto.randomUUID();browse.current=id;setPending('browse');
      const value=await native.browseMdns(selected,id,token.signal);await fresh(token,next);
      if(!token.signal.aborted&&next===generation.current){if(mdnsScopeId.current===value.scopeId){setMdnsReport(value);setNow(Date.now());}
        if(value.status==='scope-changed')setError('Сеть изменилась. Повторите выбор интерфейса.');}
    }catch(e){if(!token.signal.aborted&&next===generation.current){setError(e instanceof Error?e.message:'Поиск не завершён.');try{await fresh(token,next);}catch{}}}
    finally{if(next===generation.current){browse.current=null;busy.current=false;setPending(null);setCancelling(false);}}
  }
  async function verifyCandidate(candidateId:string){
    if(!native||!mdnsScope||!mdnsReport||busy.current)return;busy.current=true;const next=++generation.current;controller.current?.abort();const token=new AbortController();controller.current=token;
    setPending('adopt');setError('');setCancelling(false);
    try{const selected=await native.adoptMdns(mdnsScope,mdnsReport,candidateId,token.signal);if(token.signal.aborted||next!==generation.current)return;
      acceptScope(selected);setUsed(previous=>new Set([...previous,candidateId]));await http(selected,crypto.randomUUID(),token,next);
    }catch(e){if(!token.signal.aborted&&next===generation.current){setError(e instanceof Error?e.message:'Не удалось проверить кандидата.');try{await fresh(token,next);}catch{}}}
    finally{if(next===generation.current){scan.current=null;busy.current=false;setPending(null);setCancelling(false);}}
  }
  async function cancel() {
    if (!native || cancelling || !scan.current&&!browse.current&&!inspection.current) return; setCancelling(true);
    try { if(inspection.current)await native.cancelInspection(inspection.current);else if(browse.current)await native.cancelMdns(browse.current);else if(scan.current)await native.cancelDiscovery(scan.current); } catch(e) { setCancelling(false);setError(e instanceof Error ? e.message : 'Отмена не подтверждена.'); }
  }
  async function inspect(targetId:string){
    const passport=passports.find(p=>p.targetId===targetId);if(!native||!scope||!passport||busy.current)return;
    busy.current=true;const next=++generation.current,id=crypto.randomUUID();inspection.current=id;controller.current?.abort();const token=new AbortController();controller.current=token;
    setPending('inspect');setError('');setReviewNotice('');setInspectionReport(null);setCancelling(false);
    try{const value=await native.inspectEquipment(scope,passport,id,token.signal);await fresh(token,next);
      if(!token.signal.aborted&&next===generation.current){if(scopeId.current===scope.scopeId)setInspectionReport(value);
        if(value.status==='scope-changed')setError('Паспорт, сеть или срок разрешения изменились. Обновите сведения и повторите чтение.');}
    }catch(e){if(!token.signal.aborted&&next===generation.current){setError(e instanceof Error?e.message:'Не удалось прочитать параметры.');try{await fresh(token,next);}catch{}}}
    finally{if(next===generation.current){inspection.current=null;busy.current=false;setPending(null);setCancelling(false);}}
  }
  async function review(targetId:string){
    const passport=passports.find(p=>p.targetId===targetId);if(!native||!scope||!passport||busy.current)return;
    busy.current=true;const next=++generation.current;controller.current?.abort();const token=new AbortController();controller.current=token;setPending('review');setError('');setReviewNotice('');
    try{const value=await native.reviewEquipment(scope,passport,token.signal);await fresh(token,next);
      if(!token.signal.aborted&&next===generation.current&&scopeId.current===scope.scopeId)setReviewNotice(value?'Выбранные сведения сохранены с источником «Пользователь». Разрешение на печать не изменилось.':'Уточнение отменено. Новые подтверждения не записаны.');
    }catch(e){if(!token.signal.aborted&&next===generation.current){setError(e instanceof Error?e.message:'Не удалось уточнить паспорт.');try{await fresh(token,next);}catch{}}}
    finally{if(next===generation.current){busy.current=false;setPending(null);}}
  }
  function trap(event: KeyboardEvent<HTMLElement>) {
    if (event.key==='Escape') { event.preventDefault(); onClose(); }
    if (event.key!=='Tab') return;
    const elements=Array.from(panel.current?.querySelectorAll<HTMLElement>('button:not(:disabled),a[href],select:not(:disabled),input:not(:disabled),summary')??[]).filter(e=>e.getClientRects().length>0);
    const first=elements[0],last=elements.at(-1);
    if (event.shiftKey && document.activeElement===first) { event.preventDefault(); last?.focus(); }
    else if (!event.shiftKey && document.activeElement===last) { event.preventDefault(); first?.focus(); }
  }
  return <div className="equipment-overlay"><section ref={panel} className="equipment-panel" role="dialog" aria-modal="true" aria-labelledby="equipment-title" onKeyDown={trap}
    data-discovery-status={pending??report?.status??(scope?'configured':'empty')} data-mdns-status={pending==='browse'?'searching':mdnsReport?.status??'none'} data-inspection-status={pending==='inspect'?'reading':inspectionReport?.status??'none'}>
    <header className="equipment-heading"><div><span className="eyebrow">ПОДКЛЮЧЕНИЕ</span><h2 id="equipment-title">Оборудование</h2></div>
      <button type="button" className="icon-button" aria-label="Закрыть оборудование" onClick={onClose}><Icon name="close" /></button></header>
    <div className="equipment-body">
      <p className="equipment-intro">Найдём объявления OctoPrint и Moonraker в выбранной сети. IP вводить не нужно. Для устройств без mDNS доступны ручные адреса.</p>
      <div className="equipment-actions"><button type="button" className="button primary" disabled={!native||!!pending} onClick={()=>void findNetwork()} aria-label="Найти сервисы в сети"><Icon name="network" size={16}/>Найти в сети</button>
        <button type="button" className="button secondary" disabled={!native||!!pending} onClick={()=>void configure()} aria-label="Выбрать область опроса">Адреса вручную</button>
        {pending==='scan'||pending==='browse'||pending==='inspect' ? <button type="button" className="button secondary" disabled={cancelling} onClick={()=>void cancel()} aria-label="Отменить опрос">{cancelling?'Завершаем…':'Отменить опрос'}</button> :
          <button type="button" className="button secondary" disabled={!native||!scope||!!pending} onClick={()=>void startScan()} aria-label="Проверить сервисы"><Icon name="arrow" size={16}/>Проверить IP</button>}
      </div>
      {!native && <p className="orientation-notice">Сетевой модуль доступен в настольном приложении.</p>}
      {pending && <p className="equipment-progress" role="status"><span className="spinner small"/>{pending==='inspect'?'Подтвердите чтение в системном окне · запрос до 3 секунд':pending==='review'?'Сверьте сведения в системном окне':pending==='scan'?'Проверяем выбранные адреса · до 15 секунд':pending==='browse'?'Ищем mDNS-объявления · 2 секунды':pending==='configure'||pending==='mdns-configure'?'Выберите область в системном окне':pending==='adopt'?'Повторно проверяем адрес объявления':'Получаем состояние'}</p>}
      {error && <p className="inline-error" role="alert">{error}</p>}
      {reviewNotice&&<p className="orientation-notice" role="status" data-review-notice>{reviewNotice}</p>}
      {mdnsReport && <section className="mdns-results"><div className="mdns-results-heading"><h3>Объявления в сети · {mdnsReport.candidates.length}</h3><span className={mdnsReport.fixture?'mock-badge':'scope-badge'}>{mdnsReport.fixture?'Тестовый UDP':'mDNS'}</span></div>
        <p className="field-note">{mdnsScope?.networkLabel} · объявления не подтверждают оборудование. Проверка выполняет фиксированный HTTP-запрос без авторизации.</p>
        {mdnsReport.candidates.map(candidate=>{const expired=Date.parse(candidate.expiresAt)<=now;return <article className="mdns-candidate" key={candidate.candidateId} data-mdns-candidate={candidate.candidateId}>
          <div><strong>{candidate.protocol==='octoprint'?'OctoPrint':'Moonraker'}</strong><p>{candidate.address}:{candidate.port} · HTTP</p></div>
          <button type="button" className="button secondary compact" disabled={!!pending||expired||used.has(candidate.candidateId)} onClick={()=>void verifyCandidate(candidate.candidateId)} aria-label={`Проверить найденный сервис ${candidate.address}:${candidate.port}`}>
            {used.has(candidate.candidateId)?'Выбран':expired?'Истекло':'Проверить'}</button></article>;})}
        {mdnsReport.status==='completed'&&mdnsReport.candidates.length===0&&<p className="orientation-notice">За две секунды полных объявлений не получено. Устройство может не поддерживать mDNS; можно повторить поиск или ввести IP.</p>}
        {mdnsReport.status!=='completed'&&<p className="orientation-notice" role="status">{mdnsReport.status==='cancelled'?'Поиск отменён.':mdnsReport.status==='limited'?'Достигнут предел данных поиска. Частичный список не опубликован.':mdnsReport.status==='unavailable'?'mDNS недоступен на этом интерфейсе.':'Область поиска отозвана.'}</p>}
        {mdnsReport.candidates.length>0&&<p className="field-note">Объявления живут до 10 секунд. Если срок истёк, повторите поиск. Проверка выполняется без авторизации.</p>}
      </section>}
      {scope && <section className="equipment-scope"><div><strong>{scope.networkLabel}</strong><span className={scope.fixture?'mock-badge':'scope-badge'}>{scope.fixture?'Тестовый loopback':'Явные IP'}</span></div>
        <p>Разрешение до {new Date(scope.expiresAt).toLocaleTimeString('ru-RU',{hour:'2-digit',minute:'2-digit'})} · {scope.targets.length} {scope.targets.length===1?'адрес':'адресов'} · без авторизации</p></section>}
      {!scope && !mdnsReport && !pending && <div className="equipment-empty"><Icon name="network" size={32}/><strong>Начнём с поиска в сети</strong><p>Выберите интерфейс для mDNS или задайте IP вручную. Модель принтера пока не подтверждена.</p></div>}
      {scope && <div className="equipment-targets">{scope.targets.map(target=>{
        const result=report?.results.find(r=>r.targetId===target.targetId);
        return <article className="equipment-target" key={target.targetId} data-probe-status={result?.status??'unprobed'}><div className="equipment-target-main"><span className="equipment-target-icon"><Icon name="network" size={21}/></span>
          <div><h3>{target.address}:{target.port}</h3><p>{target.protocol==='octoprint'?'OctoPrint':'Moonraker'} · {target.useTls?'HTTPS':'HTTP'}{result?.serviceVersion?` · ${target.protocol==='moonraker'?'Klipper ':''}${result.serviceVersion}`:''}</p></div></div>
          <span className="probe-status">{result?labels[result.status]:'Ожидает проверки'}</span>
          {result && <p className="equipment-target-note">{result.status==='service-detected'?'Ответ соответствует протоколу. Физический принтер ещё не подтверждён.':result.status==='authentication-required'?'Endpoint требует авторизацию. Его продукт и оборудование пока неизвестны.':'Этот результат не доказывает, что принтер отсутствует или несовместим.'}</p>}
          {passports.find(p=>p.targetId===target.targetId)&&<EquipmentPassportView passport={passports.find(p=>p.targetId===target.targetId)!} now={now} busy={!!pending}
            targetLabel={`${target.address}:${target.port}`} onReview={()=>void review(target.targetId)} onInspect={target.protocol==='moonraker'?()=>void inspect(target.targetId):undefined}/>}
          {inspectionReport?.targetId===target.targetId&&<p className="inspection-result" role="status">{inspectionMessages[inspectionReport.status]}</p>}
        </article>;
      })}</div>}
      {report && report.status!=='completed' && <p className="orientation-notice" role="status">{report.status==='cancelled'?'Опрос отменён. Промежуточные ответы не опубликованы.':report.status==='timed-out'?'Общее время опроса истекло. Можно повторить.':'Область опроса отозвана.'}</p>}
      <section className="equipment-unknowns"><h3>Для подготовки ещё нужны</h3><p>Модель, рабочая область и проверенный профиль. Состояние сопла и материала показано в паспорте.</p><span><Icon name="shield" size={14}/>Физическая печать отключена</span></section>
    </div>
  </section></div>;
}
