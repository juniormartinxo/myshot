using System;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace MyShot {
 // Divide um laço entre os núcleos, como o Parallel.For, mas a thread da janela espera os ajudantes sem processar mensagens.
 // O Parallel.For espera bombeando mensagens (a thread da janela é STA): uma pintura entrava no meio do desenho, com
 // bitmaps travados por LockBits, e o editor parava com "Bitmap region is already locked".
 internal static class Workers {
  sealed class Job {
   readonly int count;readonly Action<int> body;
   int next=-1;internal int Done;internal ExceptionDispatchInfo Error;
   internal Job(int count,Action<int> body){this.count=count;this.body=body;}
   // Cada um pega o próximo índice livre até acabar; um ajudante que chega atrasado não encontra trabalho e sai.
   internal void Run(){
    for(int i;(i=Interlocked.Increment(ref next))<count;){
     try{if(Volatile.Read(ref Error)==null)body(i);}
     catch(Exception e){Interlocked.CompareExchange(ref Error,ExceptionDispatchInfo.Capture(e),null);}
     finally{Interlocked.Increment(ref Done);}
    }
   }
  }
  internal static void For(int count,Action<int> body){
   if(count<=0)return;
   int helpers=Math.Min(Environment.ProcessorCount-1,count-1);
   if(helpers<=0){for(int i=0;i<count;i++)body(i);return;}
   var job=new Job(count,body);
   WaitCallback run=state=>((Job)state).Run();
   for(int i=0;i<helpers;i++)ThreadPool.UnsafeQueueUserWorkItem(run,job);
   job.Run();
   // Só falta o último índice que cada ajudante pegou: espera curta e ativa. Thread.Yield não processa mensagens.
   while(Volatile.Read(ref job.Done)<count)Thread.Yield();
   if(job.Error!=null)job.Error.Throw();
  }
 }
}
