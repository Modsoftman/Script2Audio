// SPDX-License-Identifier: MIT
//
// The entry point of the command line app. App does the work; this gives it the real console,
// network and environment.

using System;
using System.Net.Http;
using System.Text;

Console.OutputEncoding = Encoding.UTF8; // names can have accents
using var http = new HttpClient();
string key = ApiKey.Find(Environment.GetEnvironmentVariable(ApiKey.Variable),
                         Environment.CurrentDirectory);
return await App.RunAsync(args, http, key, SpeechCache.DefaultFolder, Console.Out, Console.Error);
