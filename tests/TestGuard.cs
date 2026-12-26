using System;
class Test {
 internal static int Run(){

 foreach(var s in new[]{"codex://threads/new","codex://THREADS./123","codex://threads/wake/abc","codex://connector/other","codex://connector/oauth_callback/../oauth_callback?test","codex://connector/oauth_callback?x=\"","codex://connector/oauth_callback?x= foo","https://connector/oauth_callback?test","codex://connector@threads/new"})
 if(ThreadGuard.Classify(s)!=ThreadGuard.Route.Block) throw new Exception(s);
 foreach(var s in new[]{"codex://connector/oauth_callback/example?state=fake","codex://connector/oauth_callback#test","codex://connector/oauth_callback?state=synthetic&code=mock","codex://settings/connections"})
 if(ThreadGuard.Classify(s)!=ThreadGuard.Route.Choose) throw new Exception(s);
 foreach(var s in new[]{"codex://connector/oauth_callback/?error=denied","codex://connector/oauth_callback?error=denied","codex://connector/oauth_callback?error=access_denied","codex://connector/oauth_callback?error=expired_token","codex://connector/oauth_callback#errOr=cancelled"})
 if(ThreadGuard.Classify(s)!=ThreadGuard.Route.Notice) throw new Exception("Expected explicit failure notice");
 if(ThreadGuard.Classify("codex://launch")!=ThreadGuard.Route.OpenProfile) return 2;
 if(ThreadGuard.Classify("codex://shared-thread/example")!=ThreadGuard.Route.Block || ThreadGuard.Classify("codex://settings/account")!=ThreadGuard.Route.OpenProfile) return 3;
 Console.WriteLine("21 routing checks passed");return 0;}
}
