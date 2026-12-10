import { Suspense } from "react";
import { CreateTaskScreen, TaskLoading } from "@/components/tasks/task-screens";

export default function Page() {
  return <Suspense fallback={<TaskLoading />}><CreateTaskScreen /></Suspense>;
}
