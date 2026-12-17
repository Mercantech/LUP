// The same tabular environment as reinforcement_learning.ipynb. Coordinates are row-major.
(() => {
    'use strict';
    const actions=['up','right','down','left'];
    const delta=[-4,1,4,-1], start=4, rock=5, terminal={0:2,6:-6,7:10};
    const moves=[2,1,1,1,0], gamma=.9, alpha=.5, maxSteps=30;
    const table=()=>Array.from({length:12},()=>[0,0,0,0]);
    const best=row=>row.indexOf(Math.max(...row));
    function step(state,action) {
        let next=state+delta[action];
        if(next===rock||next<0||next>=12||(action===1&&state%4===3)||(action===3&&state%4===0))next=state;
        return {state,action,next,reward:terminal[next]??-1,done:next in terminal};
    }
    function update(Q,t,rate=alpha,discount=gamma) {
        const {state,action,reward,next,done}=t;
        const old=Q[state][action];
        const target=reward+(done?0:discount*Math.max(...Q[next]));
        const error=target-old;
        Q[state][action]=old+rate*error;
        return {old,target,error,value:Q[state][action]};
    }
    function follow(policy,initial=start){
        const path=[initial], rewards=[], transitions=[];
        let state=initial;
        for(let i=0;i<maxSteps;i++) {
            const a=policy(state,i);
            if(a==null || state in terminal)break;
            const t=step(state,a);
            transitions.push(t);
            path.push(t.next);
            rewards.push(t.reward);
            state=t.next;
            if(t.done)break;
        }
        return {path,rewards,transitions,total:rewards.reduce((a,b)=>a+b,0),end:state};
    }
    const route=follow((_,i)=>moves[i]);
    const evaluate=(Q,initial=start)=>follow(s=>best(Q[s]),initial);
    function guided(n) {
        const Q=table();
        for(let i=0;i<n;i++) for(const t of route.transitions)update(Q,t);
        return Q;
    }
    // Local, seeded random stream for repeatable demonstrations independent of slide order.
    function randomStream(seed) {
        let x=seed;
        return ()=>{
            x=(x+0x6d2b79f5)|0;
            let t=Math.imul(x^(x>>>15),1|x);
            t^=t+Math.imul(t^(t>>>7),61|t);
            return ((t^(t>>>14))>>>0)/4294967296;
        };
    }
    function choose(row,epsilon,rng) {
        const explore=rng()<epsilon;
        const top=Math.max(...row);
        const options=[0,1,2,3].filter(a=>explore||row[a]===top);
        return {action:options[Math.floor(options.length*rng())],explore};
    }
    function trainer(epsilon,seed=7) {
        const Q=table(),history=[], visits=Array(12).fill(0);
        const rng=randomStream(seed);
        let water=0;
        function run(count) {
            for(let i=0;i<count;i++){
                let state=start,total=0;
                for(let j=0;j<maxSteps;j++){
                    visits[state]++;
                    const {action}=choose(Q[state],epsilon,rng);
                    const t=step(state,action);
                    update(Q,t);
                    total+=t.reward;
                    state=t.next;
                    if(t.done) break;
                }
                if(state===7)water++;
                history.push({total,end:state});
            }
            return {Q,history,visits,water,result:evaluate(Q)};
        }
        return {run};
    }
    const discounted=(rewards,g=gamma)=>rewards.reduceRight((sum,r)=>r+g*sum,0);
    window.garden={start,terminal,rock,actions,moves,route,gamma,alpha,maxSteps,randomStream,step,table,update,follow,evaluate,trainer,guided,discounted,best,choose};
    const reduced=matchMedia('(prefers-reduced-motion: reduce)');
    function move(node,frames,duration=440,delay=0,easing='cubic-bezier(.2,.8,.25,1)'){
        if(node&&!reduced.matches)return node.animate(frames,{duration,delay,easing,fill:'backwards'});
    }
    const enter=(node,delay=0)=>move(node,[{transform:'translateY(17px)',opacity:0},{transform:'none',opacity:1}],380,delay);
    const find=(s,root=document)=>root.querySelector(s);
    const all=(s,root=document)=>[...root.querySelectorAll(s)];
    const fmt=(n,d=2)=>n.toFixed(d).replace('.',',').replace('-','−');
    const arrows=['↑','→','↓','←'];
    function feedback(section,text,type='',animate=true){
        const el=find('[role=status]',section);
        el.textContent=text;
        el.className=type;
        if(animate)enter(el);
    }
    window.ui={move,enter,find,all,fmt,arrows,feedback};
})();
